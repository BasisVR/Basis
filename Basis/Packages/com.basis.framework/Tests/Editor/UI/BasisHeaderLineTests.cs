using System;
using System.IO;
using Basis.BasisUI;
using NUnit.Framework;
using UnityEngine;

namespace Basis.Tests.UI
{
    /// <summary>The line beside the settings title: every combination of its switches, and that writing it costs no memory.</summary>
    [TestFixture]
    public class BasisHeaderLineTests
    {
        private const BasisReadout Everything = (BasisReadout)((int)BasisReadout.Seconds * 2 - 1);

        private static readonly BasisReadings Online = new BasisReadings
        {
            Hour = 9, Minute = 5, Second = 7, Connected = true, RoundTrip = 42, OneWay = 21, Players = 3, PlayerLimit = 40, FrameRate = 80f, LowestRate = 71.6f, HighestRate = 80.2f, SessionSeconds = 3725,
        };

        private static string Line(BasisReadout shown, BasisReadings readings)
        {
            BasisHeaderLine line = new BasisHeaderLine("Time:", "Session:");
            line.Write(shown, readings);
            return new string(line.Text, 0, line.Length);
        }

        [Test]
        public void EveryCombinationShowsWhatIsPickedAndNothingElse()
        {
            (BasisReadout Readout, string Text)[] parts =
            {
                (BasisReadout.Time, null), (BasisReadout.Session, "Session:1:02:05"), (BasisReadout.RoundTrip, "RTT:42"), (BasisReadout.OneWay, "STT:21"),
                (BasisReadout.Players, "CCU:3/40"), (BasisReadout.FrameRate, "FPS:80.00"), (BasisReadout.LowHigh, "LOW:72\u00A0HIGH:80"), (BasisReadout.FrameTime, "MS:12.50"),
            };
            for (int shown = 0; shown <= (int)Everything; shown++)
            {
                bool halfDay = ((BasisReadout)shown & BasisReadout.HalfDayClock) != 0, seconds = ((BasisReadout)shown & BasisReadout.Seconds) != 0;
                parts[0].Text = "Time:" + (halfDay ? "9" : "09") + ":05" + (seconds ? ":07" : "") + (halfDay ? "\u00A0AM" : "");
                foreach (bool connected in new[] { true, false })
                {
                    BasisReadings readings = Online;
                    readings.Connected = connected;
                    string expected = string.Join(" ", Array.ConvertAll(Array.FindAll(parts, part => ((BasisReadout)shown & part.Readout) != 0 && (connected || (part.Readout & BasisReadout.NeedsServer) == 0)), part => part.Text));
                    Assert.That(Line((BasisReadout)shown, readings), Is.EqualTo(expected));
                }
            }
        }

        [TestCase(0, "12:05\u00A0AM")]
        [TestCase(12, "12:05\u00A0PM")]
        [TestCase(23, "11:05\u00A0PM")]
        public void TheHalfDayClockKnowsNoonAndMidnight(int hour, string expected)
        {
            BasisReadings readings = Online;
            readings.Hour = hour;
            Assert.That(Line(BasisReadout.Time | BasisReadout.HalfDayClock, readings), Is.EqualTo("Time:" + expected));
        }

        [Test]
        public void EveryCharacterKnowsItsReadout()
        {
            BasisHeaderLine line = new BasisHeaderLine("Time:", "Session:");
            line.Write(BasisReadout.Time | BasisReadout.RoundTrip | BasisReadout.FrameRate, Online);
            string text = new string(line.Text, 0, line.Length);
            Assert.That(line.ItemAt(0), Is.EqualTo(BasisReadout.Time));
            Assert.That(line.ItemAt(text.IndexOf("42", StringComparison.Ordinal)), Is.EqualTo(BasisReadout.RoundTrip));
            Assert.That(line.ItemAt(text.Length - 1), Is.EqualTo(BasisReadout.FrameRate));
            Assert.That(line.ItemAt(text.Length), Is.EqualTo(BasisReadout.None));
        }

        [Test]
        public void TheSameNumbersAreNotWrittenAgain()
        {
            BasisHeaderLine line = new BasisHeaderLine("Time:", "Session:");
            BasisReadings readings = Online;
            Assert.That(line.Write(Everything, readings), Is.True);
            Assert.That(line.Write(Everything, readings), Is.False);
            readings.Second++;
            Assert.That(line.Write(Everything, readings), Is.True);
        }

        [Test]
        public void WritingItAllocatesNothing()
        {
            BasisHeaderLine line = new BasisHeaderLine("Time:", "Session:");
            BasisReadings readings = Online;
            line.Write(Everything, readings);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int Index = 0; Index < 1000; Index++)
            {
                readings.Second = Index % 60;
                readings.FrameRate = 60f + Index * 0.01f;
                line.Write(Everything, readings);
            }
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero);
        }

        [Test]
        public void ItFitsInEveryLanguage()
        {
            BasisReadings longest = new BasisReadings
            {
                Hour = 23, Minute = 59, Second = 59, Connected = true, RoundTrip = int.MinValue, OneWay = int.MinValue, Players = int.MaxValue, PlayerLimit = int.MaxValue, FrameRate = 1e9f, LowestRate = 1e9f, HighestRate = 1e9f, SessionSeconds = int.MaxValue,
            };
            foreach (string file in Directory.GetFiles("Packages/com.basis.framework/BasisUI/Localization/Languages", "*.json"))
            {
                BasisLocalizationFile table = JsonUtility.FromJson<BasisLocalizationFile>(File.ReadAllText(file));
                string Label(string key) => Array.Find(table.entries, entry => entry.key == key).value;
                BasisHeaderLine line = new BasisHeaderLine(Label("settings.header.time"), Label("settings.readouts.sessionLabel"));
                line.Write(Everything, longest);
                Assert.That(line.Length, Is.LessThan(BasisHeaderLine.Capacity), file);
            }
        }

        [Test]
        public void ALabelThatIsTooLongIsCutAndNotAnError()
        {
            BasisHeaderLine line = new BasisHeaderLine(new string('x', BasisHeaderLine.Capacity * 2), null);
            line.Write(Everything, Online);
            Assert.That(line.Length, Is.EqualTo(BasisHeaderLine.Capacity));
        }

        [Serializable]
        private sealed class BasisLocalizationFile
        {
            public Entry[] entries;

            [Serializable]
            public struct Entry
            {
                public string key, value;
            }
        }
    }
}
