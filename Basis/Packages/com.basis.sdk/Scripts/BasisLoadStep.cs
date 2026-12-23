using System;
using System.Diagnostics;
using System.Threading.Tasks;

public sealed class BasisLoadStep : IDisposable
{
    public const int TickMilliseconds = 100;
    private readonly object sync = new object();
    private readonly BasisProgressReport progress;
    private readonly string stage, kind;
    private readonly double units, expected;
    private readonly long bytes;
    private readonly long started = Stopwatch.GetTimestamp();
    private float observed;
    private bool ended;

    internal BasisLoadStep(BasisProgressReport progress, string stage, string kind, double units, double expected, long bytes)
    {
        this.progress = progress;
        this.stage = stage;
        this.kind = kind;
        this.units = units;
        this.expected = expected;
        this.bytes = bytes;
        if (progress != null)
        {
            progress.ReportProgress(string.Empty, BasisProgressReport.MinValue, stage);
            _ = Run();
        }
    }

    private double Elapsed => (Stopwatch.GetTimestamp() - started) / (double)Stopwatch.Frequency;

    public void Observe(float fraction)
    {
        lock (sync)
        {
            if (ended || float.IsNaN(fraction))
            {
                return;
            }
            observed = Math.Max(observed, Math.Clamp(fraction, 0f, 1f));
            Report();
        }
    }

    public void Complete()
    {
        lock (sync)
        {
            if (ended)
            {
                return;
            }
            ended = true;
            observed = 1f;
            BasisLoadPace.Learn(kind, Elapsed / units);
            Report();
        }
    }

    public void Dispose()
    {
        lock (sync)
        {
            ended = true;
        }
    }

    private void Report()
    {
        if (progress == null)
        {
            return;
        }
        double fraction = Math.Max(observed, BasisLoadPace.Fraction(Elapsed, expected));
        BasisProgressCount count = bytes > 0L && observed > 0f ? BasisProgressCount.Bytes((long)(bytes * (double)observed), bytes) : default;
        progress.ReportProgress(string.Empty, (float)(BasisProgressReport.MaxValue * fraction), stage, count);
    }

    private async Task Run()
    {
        try
        {
            while (true)
            {
                await BasisTasks.Delay(TickMilliseconds).ConfigureAwait(!BasisTasks.ThreadsAvailable);
                lock (sync)
                {
                    if (ended || Elapsed > 10d * expected + 60d)
                    {
                        return;
                    }
                    Report();
                }
            }
        }
        catch (Exception ex)
        {
            BasisDebug.LogWarning($"Load progress for {stage} stopped: {ex.Message}", BasisDebug.LogTag.Event);
        }
    }
}
