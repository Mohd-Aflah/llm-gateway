// Daily spending limits that hold when many requests arrive together. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

namespace Gateway.Core;

/// <summary>What one application has spent and set aside on one day (UTC).</summary>
public sealed class Account(DateOnly day, decimal spent)
{
    public DateOnly Day { get; } = day;
    public decimal Spent { get; internal set; } = spent;
    public decimal Reserved { get; internal set; }
}

/// <summary>
/// The rule: money spent plus money set aside never passes the budget. The worst case is set aside before a call,
/// in one locked step, and replaced by the real cost after it.
/// </summary>
public sealed class BudgetLedger
{
    private readonly Lock gate = new();
    private readonly Dictionary<string, Account> accounts = [];
    private readonly IGatewayStore store;
    private readonly TimeProvider time;

    public BudgetLedger(IGatewayStore store, TimeProvider time)
    {
        (this.store, this.time) = (store, time);
        foreach (var (app, amount) in store.ChargesOn(Today)) accounts[app] = new Account(Today, amount);
    }

    public DateOnly Today => DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);

    public (decimal Spent, decimal Reserved) Read(string app)
    {
        lock (gate)
        {
            var account = Open(app);
            return (account.Spent, account.Reserved);
        }
    }

    /// <summary>Sets money aside, or returns null when the budget has no room for it.</summary>
    public Reservation? TryReserve(string app, decimal dailyBudget, decimal worstCase)
    {
        Account account;
        lock (gate)
        {
            account = Open(app);
            if (account.Spent + account.Reserved + worstCase > dailyBudget) return null;
            account.Reserved += worstCase;
        }
        try
        {
            // Written before the call, so a crash during the call still counts the money.
            return new Reservation(this, account, worstCase, store.OpenCharge(app, account.Day, worstCase));
        }
        catch
        {
            Finish(account, worstCase, 0);
            throw;
        }
    }

    private Account Open(string app)
    {
        if (accounts.TryGetValue(app, out var account) && account.Day == Today) return account;
        return accounts[app] = new Account(Today, 0);
    }

    private void Finish(Account account, decimal reserved, decimal cost)
    {
        lock (gate)
        {
            account.Reserved -= reserved;
            account.Spent += cost;
        }
    }

    /// <summary>
    /// Money set aside for one call. If nobody settles it, disposing counts all of it as spent,
    /// because a call that ended in an unknown way may still be billed.
    /// </summary>
    public sealed class Reservation(BudgetLedger ledger, Account account, decimal amount, long chargeId) : IDisposable
    {
        private bool settled;

        public decimal Amount => amount;

        public void Settle(decimal cost)
        {
            if (settled) throw new InvalidOperationException("This reservation is already settled.");
            settled = true;
            ledger.Finish(account, amount, cost);
            ledger.store.SettleCharge(chargeId, cost);
        }

        public void Dispose()
        {
            if (!settled) Settle(amount);
        }
    }
}
