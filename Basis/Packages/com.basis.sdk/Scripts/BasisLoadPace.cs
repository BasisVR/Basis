using Unity.Scripting.LifecycleManagement;
using System;
using System.Collections.Concurrent;

[NoAutoStaticsCleanup]
public static class BasisLoadPace
{
    private static readonly ConcurrentDictionary<string, double> paces = new ConcurrentDictionary<string, double>(StringComparer.Ordinal);

    public static BasisLoadStep Begin(BasisProgressReport progress, string stage, string kind, double units, double secondsPerUnit, long bytes = 0L)
    {
        units = Math.Max(1d, units);
        double pace = kind != null && paces.TryGetValue(kind, out double learned) ? learned : secondsPerUnit;
        return new BasisLoadStep(progress, stage, kind, units, Math.Max(0.05d, units * pace), bytes);
    }

    public static double Fraction(double elapsed, double expected)
    {
        if (expected <= 0d)
        {
            return 1d;
        }
        if (elapsed <= expected)
        {
            return 0.9d * Math.Max(0d, elapsed) / expected;
        }
        return 0.9d + 0.1d * (1d - Math.Exp(-(elapsed - expected) / expected));
    }

    internal static void Learn(string kind, double secondsPerUnit)
    {
        if (kind != null)
        {
            paces.AddOrUpdate(kind, secondsPerUnit, (_, old) => 0.5d * old + 0.5d * secondsPerUnit);
        }
    }
}
