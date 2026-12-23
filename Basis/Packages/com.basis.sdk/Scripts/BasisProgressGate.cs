using System;
using System.Diagnostics;
using System.Threading.Tasks;

internal sealed class BasisProgressGate
{
    public const float Threshold = 0.1f;
    public const double Interval = 0.15, StageInterval = 0.05, Heartbeat = 5.0;

    private readonly object sync = new object();
    private readonly Action<float, string> sink;
    private readonly Func<double> clock;
    private readonly double interval;
    private readonly double stageInterval;
    private float last = float.NegativeInfinity;
    private double lastAt = double.NegativeInfinity;
    private string lastStage = string.Empty;
    private BasisProgressCount lastCount;
    private float heldProgress;
    private string heldStage;
    private BasisProgressCount heldCount;
    private bool held, armed, ended;

    public BasisProgressGate(Action<float, string> sink, Func<double> clock, double interval, double stageInterval)
    {
        this.sink = sink;
        this.clock = clock;
        this.interval = interval;
        this.stageInterval = stageInterval;
    }

    public void Report(float progress, string stage, BasisProgressCount count)
    {
        stage ??= string.Empty;
        lock (sync)
        {
            if (ended)
            {
                return;
            }
            if (progress < last)
            {
                progress = last;
            }
            double now = Now();
            if (progress >= BasisProgressReport.MaxValue)
            {
                ended = true;
                Pass(progress, stage, count, now);
                return;
            }
            double since = now - lastAt;
            bool sameStage = string.Equals(stage, lastStage, StringComparison.Ordinal);
            if (sameStage && count.Equals(lastCount) && progress - last < Threshold && since < Heartbeat)
            {
                return;
            }
            double wait = sameStage ? interval : stageInterval;
            if (since < wait)
            {
                held = true;
                heldProgress = progress;
                heldStage = stage;
                heldCount = count;
                Arm(wait - since);
                return;
            }
            Pass(progress, stage, count, now);
        }
    }

    public void Flush()
    {
        lock (sync)
        {
            armed = false;
            if (held && !ended)
            {
                Pass(Math.Max(heldProgress, last), heldStage, heldCount, Now());
            }
        }
    }

    private double Now()
    {
        return clock != null ? clock() : Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
    }

    private void Pass(float progress, string stage, BasisProgressCount count, double now)
    {
        held = false;
        last = progress;
        lastAt = now;
        lastStage = stage;
        lastCount = count;
        sink(progress, BasisLoadStage.Text(stage, count));
    }

    private void Arm(double seconds)
    {
        if (armed || clock != null)
        {
            return;
        }
        armed = true;
        _ = FlushLater(Math.Max(1, (int)Math.Ceiling(seconds * 1000d)));
    }

    private async Task FlushLater(int milliseconds)
    {
        try
        {
            await BasisTasks.Delay(milliseconds).ConfigureAwait(!BasisTasks.ThreadsAvailable);
            Flush();
        }
        catch (Exception ex)
        {
            BasisDebug.LogWarning($"Held load progress could not be passed on: {ex.Message}", BasisDebug.LogTag.Event);
        }
    }
}
