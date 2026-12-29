// Keeps apps, charges and usage records in one SQLite file. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

using System.Globalization;
using System.Text.Json;
using Gateway.Core;
using Microsoft.Data.Sqlite;

namespace Gateway.Server;

/// <summary>
/// A lock file is held while the server runs, because two gateways sharing a database would each spend the full
/// budget.
/// Money is stored as text, since SQLite has no exact decimal type.
/// </summary>
public sealed class SqliteStore : IGatewayStore, IDisposable
{
    private const int MostRecords = 100_000;
    private readonly Lock gate = new();
    private readonly FileStream ownership;
    private readonly SqliteConnection connection;
    private int sinceCleaning;

    public SqliteStore(string path)
    {
        ownership = Claim(path);
        var options = new SqliteConnectionStringBuilder { DataSource = path, Pooling = false };
        connection = new SqliteConnection(options.ToString());
        connection.Open();
        Run("""
            PRAGMA journal_mode = WAL;
            PRAGMA synchronous = NORMAL;
            CREATE TABLE IF NOT EXISTS apps (id TEXT PRIMARY KEY, key_hash TEXT NOT NULL, policy TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS charges (
                id INTEGER PRIMARY KEY, app TEXT NOT NULL, day TEXT NOT NULL, amount TEXT NOT NULL);
            CREATE INDEX IF NOT EXISTS charges_by_day ON charges (day);
            CREATE TABLE IF NOT EXISTS usage (number INTEGER PRIMARY KEY, record TEXT NOT NULL);
            """);
    }

    public IReadOnlyList<StoredApp> LoadApps() => Query(
        "SELECT id, key_hash, policy FROM apps",
        row => new StoredApp(
            row.GetString(0),
            row.GetString(1),
            JsonSerializer.Deserialize(row.GetString(2), GatewayJson.Default.AppPolicy)!));

    public void SaveApp(StoredApp app) => Run(
        "INSERT INTO apps (id, key_hash, policy) VALUES ($id, $hash, $policy)",
        ("$id", app.Id),
        ("$hash", app.KeyHash),
        ("$policy", JsonSerializer.Serialize(app.Policy, GatewayJson.Default.AppPolicy)));

    public void RemoveApp(string id) => Run("DELETE FROM apps WHERE id = $id", ("$id", id));

    public long OpenCharge(string app, DateOnly day, decimal worstCase) => Query(
        "INSERT INTO charges (app, day, amount) VALUES ($app, $day, $amount) RETURNING id",
        row => row.GetInt64(0),
        ("$app", app),
        ("$day", Text(day)),
        ("$amount", Text(worstCase)))[0];

    public void SettleCharge(long id, decimal cost) => Run(
        "UPDATE charges SET amount = $amount WHERE id = $id", ("$amount", Text(cost)), ("$id", id));

    public IReadOnlyDictionary<string, decimal> ChargesOn(DateOnly day) => Query(
            "SELECT app, amount FROM charges WHERE day = $day",
            row => (App: row.GetString(0), Amount: decimal.Parse(row.GetString(1), CultureInfo.InvariantCulture)),
            ("$day", Text(day)))
        .GroupBy(charge => charge.App)
        .ToDictionary(group => group.Key, group => group.Sum(charge => charge.Amount));

    public void AddUsage(UsageRecord record)
    {
        Run("INSERT INTO usage (record) VALUES ($record)",
            ("$record", JsonSerializer.Serialize(record, GatewayJson.Default.UsageRecord)));
        if (Interlocked.Increment(ref sinceCleaning) % 1_000 == 0)
            Run($"DELETE FROM usage WHERE number <= (SELECT MAX(number) FROM usage) - {MostRecords}");
    }

    public IReadOnlyList<UsageRecord> RecentUsage(int count) => Query(
        "SELECT record FROM usage ORDER BY number DESC LIMIT $count",
        row => JsonSerializer.Deserialize(row.GetString(0), GatewayJson.Default.UsageRecord)!,
        ("$count", count));

    public void Dispose()
    {
        connection.Dispose();
        ownership.Dispose();
    }

    private static FileStream Claim(string path)
    {
        try
        {
            return new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException error)
        {
            throw new InvalidOperationException($"{path} cannot be used. Is another gateway running on it?", error);
        }
    }

    private static string Text(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Text(decimal amount) => amount.ToString(CultureInfo.InvariantCulture);

    private void Run(string sql, params ReadOnlySpan<(string Name, object Value)> values)
    {
        lock (gate)
        {
            using var command = Prepare(sql, values);
            command.ExecuteNonQuery();
        }
    }

    private List<T> Query<T>(
        string sql, Func<SqliteDataReader, T> read, params ReadOnlySpan<(string Name, object Value)> values)
    {
        lock (gate)
        {
            using var command = Prepare(sql, values);
            using var reader = command.ExecuteReader();
            var rows = new List<T>();
            while (reader.Read()) rows.Add(read(reader));
            return rows;
        }
    }

    private SqliteCommand Prepare(string sql, ReadOnlySpan<(string Name, object Value)> values)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in values) command.Parameters.AddWithValue(name, value);
        return command;
    }
}
