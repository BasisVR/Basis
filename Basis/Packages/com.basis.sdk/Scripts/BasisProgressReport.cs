using System;

public class BasisProgressReport
{
    // Delegate definitions for various stages of progress
    public delegate void ProgressReportState(string UniqueID, float progress, string eventDescription);
    public event ProgressReportState OnProgressReport;
    public const float MaxValue = 100f;
    public const float MinValue = 0f;
    public const float StageCeiling = MaxValue - 1f;
    private readonly BasisProgressReport parent;
    private readonly string parentKey;
    private readonly float rangeStart;
    private readonly float rangeEnd;
    private readonly BasisProgressGate gate;
    private float furthest;

    public BasisProgressReport()
    {
    }

    private BasisProgressReport(BasisProgressReport parent, string parentKey, float rangeStart, float rangeEnd)
    {
        this.parent = parent;
        this.parentKey = parentKey;
        this.rangeStart = rangeStart;
        this.rangeEnd = rangeEnd;
    }

    private BasisProgressReport(BasisProgressReport parent, string parentKey, Func<double> clock, double interval, double stageInterval) : this(parent, parentKey, MinValue, MaxValue)
    {
        gate = new BasisProgressGate(PassUp, clock, interval, stageInterval);
    }

    public float Furthest => furthest;

    private bool IsGated
    {
        get
        {
            for (BasisProgressReport node = this; node != null; node = node.parent)
            {
                if (node.gate != null)
                {
                    return true;
                }
            }
            return false;
        }
    }

    public BasisProgressReport Stage(string key, float rangeStart, float rangeEnd)
    {
        return new BasisProgressReport(this, key, Math.Clamp(rangeStart, MinValue, MaxValue), Math.Clamp(rangeEnd, MinValue, MaxValue));
    }

    public BasisProgressReport BeginLoad(string key)
    {
        return BeginLoad(key, null, BasisProgressGate.Interval, BasisProgressGate.StageInterval);
    }

    public BasisProgressReport BeginLoad(string key, Func<double> clock, double interval, double stageInterval)
    {
        return IsGated ? Stage(key, MinValue, MaxValue) : new BasisProgressReport(this, key, clock, interval, stageInterval);
    }

    public BasisProgressReport Next(float weight, float rest)
    {
        float from = furthest;
        float total = weight + rest;
        float share = total > 0f ? Math.Clamp(weight / total, 0f, 1f) : 1f;
        return new BasisProgressReport(this, parentKey, from, from + (MaxValue - from) * share);
    }

    /// <summary>
    /// Reports the current progress along with an event description.
    /// Ensures that progress is between 0 and 100.
    /// </summary>
    /// <param name="UniqueID">A Unique ID.</param>
    /// <param name="progress">A float value between 0 and 100 representing the progress.</param>
    /// <param name="eventDescription">A string describing the current event or stage.</param>
    public void ReportProgress(string UniqueID, float progress, string eventDescription)
    {
        Report(UniqueID, progress, eventDescription, default, false);
    }

    public void ReportProgress(string UniqueID, float progress, string eventDescription, BasisProgressCount count)
    {
        Report(UniqueID, progress, eventDescription, count, false);
    }

    public void ReportCount(string UniqueID, int done, int total, string eventDescription)
    {
        BasisProgressCount count = BasisProgressCount.Items(done, total);
        Report(UniqueID, count.Percentage, eventDescription, count, false);
    }

    public void ReportBytes(string UniqueID, long done, long total, string eventDescription)
    {
        BasisProgressCount count = BasisProgressCount.Bytes(done, total);
        Report(UniqueID, count.Percentage, eventDescription, count, false);
    }

    private void Report(string key, float progress, string eventDescription, BasisProgressCount count, bool staged)
    {
        progress = float.IsNaN(progress) ? MinValue : Math.Clamp(progress, MinValue, MaxValue); // Ensuring progress is within bounds
        if (progress > furthest)
        {
            furthest = progress;
        }
        if (gate != null)
        {
            gate.Report(staged ? Math.Min(progress, StageCeiling) : progress, eventDescription, count);
            return;
        }
        if (parent != null)
        {
            parent.Report(parentKey, rangeStart + (rangeEnd - rangeStart) * (progress / MaxValue), eventDescription, count, true);
            return;
        }

        // BasisDebug.LogError("Current Progress is " + progress);
        OnProgressReport?.Invoke(key, staged ? Math.Min(progress, StageCeiling) : progress, count.HasTotal ? BasisLoadStage.Text(eventDescription, count) : eventDescription);
    }

    private void PassUp(float progress, string text)
    {
        if (parent.parent == null)
        {
            parent.OnProgressReport?.Invoke(parentKey, progress, text);
            return;
        }
        parent.Report(parentKey, progress, text, default, true);
    }

    public void Flush()
    {
        for (BasisProgressReport node = this; node != null; node = node.parent)
        {
            node.gate?.Flush();
        }
    }
}
