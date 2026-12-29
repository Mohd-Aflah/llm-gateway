// The few statistics the measurements need. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

namespace Gateway.Measure;

/// <param name="Slow">The 95th percentile.</param>
public sealed record Spread(double Median, double[] MedianRange, double Slow, double[] SlowRange);

public static class Stats
{
    private const double Z = 1.96;

    /// <summary>The ranges come from ranks alone, so they assume nothing about the shape of the times.</summary>
    public static Spread Describe(IEnumerable<double> values)
    {
        var sorted = values.Order().ToArray();
        return new Spread(At(sorted, 0.5), Range(sorted, 0.5), At(sorted, 0.95), Range(sorted, 0.95));
    }

    public static double Median(IEnumerable<double> values) => At([.. values.Order()], 0.5);

    /// <summary>Wilson's 95% range for a share.</summary>
    public static double[] ShareRange(int hits, int total)
    {
        double n = total, p = hits / n, z2 = Z * Z;
        var middle = (p + z2 / (2 * n)) / (1 + z2 / n);
        var half = Z / (1 + z2 / n) * Math.Sqrt(p * (1 - p) / n + z2 / (4 * n * n));
        return [Math.Max(0, middle - half), Math.Min(1, middle + half)];
    }

    private static double At(double[] sorted, double share) => Rank(sorted, share * (sorted.Length - 1));

    private static double[] Range(double[] sorted, double share)
    {
        var n = sorted.Length;
        var half = Z * Math.Sqrt(n * share * (1 - share));
        return [Rank(sorted, share * n - half), Rank(sorted, share * n + half)];
    }

    private static double Rank(double[] sorted, double rank) =>
        Math.Round(sorted[(int)Math.Clamp(Math.Round(rank), 0, sorted.Length - 1)], 4);
}
