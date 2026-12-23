using System.Collections.Generic;
using NUnit.Framework;

public class BasisLoadProgressTests
{
    private double now;

    private static List<(string Key, float Progress, string Info)> Capture(BasisProgressReport report)
    {
        List<(string Key, float Progress, string Info)> seen = new List<(string Key, float Progress, string Info)>();
        report.OnProgressReport += (key, progress, info) => seen.Add((key, progress, info));
        return seen;
    }

    private BasisProgressReport Begin(BasisProgressReport root)
    {
        now = 0d;
        return root.BeginLoad("world", () => now, 0.15, 0.05);
    }

    [Test]
    public void ReportsInsideTheIntervalAreHeldAndTheLatestIsFlushed()
    {
        BasisProgressReport root = new BasisProgressReport();
        List<(string Key, float Progress, string Info)> seen = Capture(root);
        BasisProgressReport load = Begin(root);
        load.ReportProgress("x", 1, "a");
        load.ReportProgress("x", 2, "a");
        load.ReportProgress("x", 3, "a");
        Assert.AreEqual(1, seen.Count);
        load.Flush();
        Assert.AreEqual(2, seen.Count);
        Assert.AreEqual(3f, seen[1].Progress);
        Assert.AreEqual("world", seen[1].Key);
    }

    [Test]
    public void NewStagePassesSoonerThanTheSameStage()
    {
        BasisProgressReport root = new BasisProgressReport();
        List<(string Key, float Progress, string Info)> seen = Capture(root);
        BasisProgressReport load = Begin(root);
        load.ReportProgress("x", 1, "a");
        now = 0.06;
        load.ReportProgress("x", 2, "a");
        Assert.AreEqual(1, seen.Count);
        load.ReportProgress("x", 2, "b");
        Assert.AreEqual(2, seen.Count);
        Assert.AreEqual("b", seen[1].Info);
    }

    [Test]
    public void ProgressNeverMovesBackwards()
    {
        BasisProgressReport root = new BasisProgressReport();
        List<(string Key, float Progress, string Info)> seen = Capture(root);
        BasisProgressReport load = Begin(root);
        load.ReportProgress("x", 40, "a");
        now = 1d;
        load.ReportProgress("x", 10, "b");
        Assert.AreEqual(40f, seen[1].Progress);
    }

    [Test]
    public void NothingFollowsTheFinalReport()
    {
        BasisProgressReport root = new BasisProgressReport();
        List<(string Key, float Progress, string Info)> seen = Capture(root);
        BasisProgressReport load = Begin(root);
        load.ReportProgress("x", 1, "a");
        load.ReportProgress("x", 50, "a");
        load.ReportProgress("x", 100, "done");
        load.Flush();
        now = 5d;
        load.ReportProgress("x", 60, "late");
        Assert.AreEqual(2, seen.Count);
        Assert.AreEqual(100f, seen[1].Progress);
    }

    [Test]
    public void NestedLoadStaysUnderTheOuterKeyAndCeiling()
    {
        BasisProgressReport root = new BasisProgressReport();
        List<(string Key, float Progress, string Info)> seen = Capture(root);
        BasisProgressReport load = Begin(root);
        BasisProgressReport inner = load.Next(100, 0).BeginLoad("inner");
        inner.ReportProgress("inner", 100, "done");
        Assert.AreEqual("world", seen[0].Key);
        Assert.AreEqual(BasisProgressReport.StageCeiling, seen[0].Progress);
    }

    [Test]
    public void NextStartsWhereTheLoadHasReached()
    {
        BasisProgressReport root = new BasisProgressReport();
        List<(string Key, float Progress, string Info)> seen = Capture(root);
        BasisProgressReport load = Begin(root);
        load.Next(50, 50).ReportProgress("x", 100, "a");
        now = 1d;
        load.Next(50, 50).ReportProgress("x", 100, "b");
        now = 2d;
        load.Next(100, 0).ReportProgress("x", 50, "c");
        Assert.AreEqual(50f, seen[0].Progress, 0.01f);
        Assert.AreEqual(75f, seen[1].Progress, 0.01f);
        Assert.AreEqual(87.5f, seen[2].Progress, 0.01f);
    }

    [Test]
    public void CountsAreWrittenBehindTheStage()
    {
        BasisProgressReport root = new BasisProgressReport();
        List<(string Key, float Progress, string Info)> seen = Capture(root);
        root.ReportCount("x", 142, 310, "Files");
        root.ReportBytes("x", 13002342, 50331648, "Data");
        root.ReportBytes("x", 5, 0, "Data");
        Assert.AreEqual("Files 142/310", seen[0].Info);
        Assert.AreEqual(45.8f, seen[0].Progress, 0.05f);
        Assert.AreEqual("Data 12.4/48.0 MB", seen[1].Info);
        Assert.AreEqual("Data", seen[2].Info);
        Assert.AreEqual(0f, seen[2].Progress);
    }

    [Test]
    public void PaceReachesNinetyPercentWhenExpectedAndNeverFills()
    {
        Assert.AreEqual(0.45d, BasisLoadPace.Fraction(5d, 10d), 1e-6);
        Assert.AreEqual(0.9d, BasisLoadPace.Fraction(10d, 10d), 1e-6);
        Assert.Greater(BasisLoadPace.Fraction(20d, 10d), 0.9d);
        Assert.Less(BasisLoadPace.Fraction(100d, 10d), 1d);
    }

    [Test]
    public void OnlyACompletedStepFillsItsStage()
    {
        BasisProgressReport stopped = new BasisProgressReport();
        using (BasisLoadPace.Begin(stopped, "a", null, 1d, 100d))
        {
        }
        Assert.Less(stopped.Furthest, 5f);
        BasisProgressReport finished = new BasisProgressReport();
        using (BasisLoadStep step = BasisLoadPace.Begin(finished, "a", null, 1d, 100d))
        {
            step.Observe(0.5f);
            Assert.AreEqual(50f, finished.Furthest, 0.01f);
            step.Complete();
        }
        Assert.AreEqual(100f, finished.Furthest, 0.01f);
    }
}
