using Basis.BasisUI;
using NUnit.Framework;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;

namespace Basis.Tests.UI
{
    /// <summary>What waits on the Admin page, when it is sent and dropped, and when the question about it is asked.</summary>
    [TestFixture]
    public class BasisAdminConfigurationTests
    {
        private readonly Dictionary<string, string> _server = new();
        private readonly List<string> _sent = new();
        private readonly List<AdminPendingChanges.Change> _notTaken = new();
        private float _now;
        private AdminPendingChanges _changes;
        private AdminField _low, _high, _switch, _behind;

        [SetUp]
        public void SetUp()
        {
            _server.Clear();
            _sent.Clear();
            _notTaken.Clear();
            _now = 0f;
            _changes = new AdminPendingChanges((request, value) =>
            {
                _sent.Add(request);
                if (request == "height")
                {
                    _sent.Add(value(_low) + "/" + value(_high));
                }
            }, () => _now);
            _changes.NotTaken += _notTaken.AddRange;
            _low = Field("low", "height", "0.123456789");
            _high = Field("high", "height", "100");
            _switch = Field("switch", "rule", AdminField.Off);
            _behind = Field("behind", "rule", "5");
            _behind.Switch = _switch;
        }

        private AdminField Field(string key, string request, string value)
        {
            _server[key] = value;
            return new AdminField { Key = key, Title = () => key, Node = "node." + request, Request = request, Server = () => _server[key] };
        }

        [Test]
        public void AValuePutBackToWhatTheServerHasNoLongerWaits()
        {
            _changes.Set(_high, "5");
            Assert.AreEqual(1, _changes.WaitingCount);
            _changes.Set(_high, "100");
            Assert.AreEqual(0, _changes.WaitingCount);
        }

        [Test]
        public void ValuesNobodyTouchedAreSentExactlyAsTheServerHasThem()
        {
            _changes.Set(_high, "5");
            _changes.Save();
            CollectionAssert.AreEqual(new[] { "height", "0.123456789/5" }, _sent);
        }

        [Test]
        public void AChangeByAnotherAdminDoesNotReplaceWhatWaits()
        {
            _changes.Set(_high, "5");
            _server["high"] = "50";
            _changes.Refresh();
            Assert.AreEqual("5", _changes.Value(_high));
            Assert.IsTrue(_changes.Find(_high).ChangedOnServer);
            List<(string Title, string Value)> rows = AdminPendingChanges.Describe(_changes.Waiting(), (a, b) => a + " to " + b, now => "now " + now, out int more);
            Assert.AreEqual("100 to 5\nnow 50", rows[0].Value);
            Assert.AreEqual(0, more);
        }

        [Test]
        public void TheSameChangeByAnotherAdminLeavesNothingToSave()
        {
            _changes.Set(_high, "5");
            _server["high"] = "5";
            _changes.Refresh();
            Assert.AreEqual(0, _changes.WaitingCount);
        }

        [Test]
        public void AnAnswerWithTheValueEndsTheChange()
        {
            _changes.Set(_high, "5");
            _changes.Save();
            Assert.IsTrue(_changes.AnySent);
            _server["high"] = "5";
            _changes.Refresh();
            _now = 60f;
            _changes.CheckAnswers();
            Assert.IsFalse(_changes.AnySent);
            Assert.IsEmpty(_notTaken);
        }

        [Test]
        public void WhatTheServerRefusesWaitsAgainAndIsReported()
        {
            _changes.Set(_high, "5");
            _changes.Save();
            _changes.Refuse("node.other");
            Assert.IsEmpty(_notTaken);
            _changes.Refuse("node.height");
            Assert.AreEqual(1, _notTaken.Count);
            Assert.AreEqual(1, _changes.WaitingCount);
        }

        [Test]
        public void NoAnswerInTimeCountsAsNotTaken()
        {
            _changes.Set(_high, "5");
            _changes.Save();
            _now = AdminPendingChanges.AnswerSeconds - 1f;
            _changes.CheckAnswers();
            Assert.IsEmpty(_notTaken);
            _now = AdminPendingChanges.AnswerSeconds;
            _changes.CheckAnswers();
            Assert.AreEqual(1, _notTaken.Count);
        }

        [Test]
        public void AValueWhoseSwitchIsOffIsNotSent()
        {
            _changes.Set(_switch, AdminField.On);
            _changes.Set(_behind, "7");
            Assert.AreEqual(2, _changes.WaitingCount);
            _changes.Set(_switch, AdminField.Off);
            Assert.AreEqual(0, _changes.WaitingCount);
        }

        [Test]
        public void TheQuestionNamesFiveAndCountsTheRest()
        {
            for (int index = 0; index < 7; index++)
            {
                _changes.Set(Field("field" + index, "request" + index, "1"), "2");
            }
            Assert.AreEqual(5, AdminPendingChanges.Describe(_changes.Waiting(), (a, b) => a + b, now => now, out int more).Count);
            Assert.AreEqual(2, more);
        }

        [Test]
        public void DroppingGivesBackWhatIsLost()
        {
            _changes.Set(_high, "5");
            _changes.Set(_switch, AdminField.On);
            Assert.AreEqual(1, _changes.Drop(change => change.Field.Node == "node.height").Count);
            Assert.AreEqual(1, _changes.WaitingCount);
        }

        // ---- When the question is asked ----

        private static bool Asks(ref AdminLeaveWatch watch, bool waits = true, bool shown = false, bool open = true, bool busy = false)
        {
            for (int frame = 0; frame < AdminLeaveWatch.GraceFrames * 2; frame++)
            {
                if (watch.Tick(waits, shown, open, busy))
                {
                    return true;
                }
            }
            return false;
        }

        [Test]
        public void LeavingForAnotherPageAsksAtOnce()
        {
            AdminLeaveWatch watch = default;
            watch.PageLeft();
            Assert.IsTrue(Asks(ref watch));
        }

        [Test]
        public void NothingWaitingOrAPageThatComesBackAsksNothing()
        {
            AdminLeaveWatch watch = default;
            watch.PageLeft();
            Assert.IsFalse(Asks(ref watch, waits: false));
            watch.PageLeft();
            Assert.IsFalse(watch.Tick(true, false, true, false));
            Assert.IsFalse(Asks(ref watch, shown: true));
            Assert.IsFalse(watch.Active);
        }

        [Test]
        public void AnotherDialogueIsWaitedFor()
        {
            AdminLeaveWatch watch = default;
            watch.PageLeft();
            Assert.IsFalse(Asks(ref watch, busy: true));
            Assert.IsTrue(Asks(ref watch));
        }

        [Test]
        public void AClosedMenuIsAskedAboutWhenItNextOpens()
        {
            AdminLeaveWatch watch = default;
            watch.PageLeft();
            Assert.IsFalse(Asks(ref watch, open: false));
            Assert.IsTrue(watch.Active);
            watch.MenuOpened();
            Assert.IsTrue(Asks(ref watch, shown: true), "even when the menu opens on the Admin page");
        }

        [Test]
        public void AQuestionTakenAwayUnansweredComesBackWithTheNextMenu()
        {
            AdminLeaveWatch watch = default;
            watch.PageLeft();
            Assert.IsTrue(Asks(ref watch));
            watch.Dismissed();
            Assert.IsFalse(Asks(ref watch));
            watch.MenuOpened();
            Assert.IsTrue(Asks(ref watch));
            watch.Answered();
            Assert.IsFalse(watch.Active);
        }

        // ---- Values ----

        [Test]
        public void NumbersKeepEveryDigit()
        {
            foreach (float value in new[] { 0.1f, 1.7000001f, 9.81f, 123456.7f, 2.55f })
            {
                Assert.AreEqual(value, float.Parse(AdminConfiguration.Text(value), System.Globalization.CultureInfo.InvariantCulture));
            }
            foreach (double value in new[] { 0.0001234567891, 33.333333333333336, 65535 })
            {
                Assert.IsTrue(AdminConfiguration.TryNumber(AdminConfiguration.Text(value), out double read));
                Assert.AreEqual(value, read);
            }
        }

        [Test]
        public void ASliderThatShowsLessThanTheServerHasChangesNothing()
        {
            Assert.IsTrue(AdminConfiguration.MaxHeight.Same("1.23", "1.2345679"));
            Assert.IsFalse(AdminConfiguration.MaxHeight.Same("1.24", "1.2345679"));
        }

        [Test]
        public void TheListOfANumberHoldsTheServersOwnValue()
        {
            CollectionAssert.AreEqual(new[] { "8", "16", "20", "32" }, AdminSteps.Entries(new double[] { 8, 16, 32, 64 }, 1, 50, true, "20"));
            CollectionAssert.AreEqual(new[] { "0.5", "0.70000001", "1" }, AdminSteps.Entries(new[] { 0.5, 1 }, 0, 1, false, "0.70000001"));
            CollectionAssert.IsSubsetOf(new[] { 200d, 500d, 100d }, AdminSteps.Around(250d));
        }

        [Test]
        public void EveryValueNamesThePermissionTheServerAsksFor()
        {
            AdminField[] fields = typeof(AdminConfiguration).GetFields(BindingFlags.Static | BindingFlags.Public).Select(field => field.GetValue(null)).OfType<AdminField>().ToArray();
            Assert.AreEqual(39, fields.Length);
            foreach (AdminField field in fields)
            {
                string expected = field.Request switch
                {
                    "name" or "motd" or "peerLimit" or "restriction" => "basis.configuration",
                    "bitrate" or "packetLength" => "basis.moderation.opusbitrate",
                    _ => "basis.moderation.globallock",
                };
                Assert.AreEqual(expected, field.Node, field.Key);
            }
            Assert.AreEqual(fields.Length, fields.Select(field => field.Key).Distinct().Count());
        }

        // ---- Locks ----

        private const string Languages = "Packages/com.basis.framework/BasisUI/Localization/Languages/";
        private static readonly Regex s_entry = new Regex("\"key\":\\s*\"([^\"]+)\",\\s*\"value\":\\s*\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.CultureInvariant);

        private static Dictionary<string, string> Texts(string path) =>
            s_entry.Matches(File.ReadAllText(path)).Cast<Match>().GroupBy(match => match.Groups[1].Value).ToDictionary(group => group.Key, group => group.First().Groups[2].Value);

        [Test]
        public void EveryLockIsNamedAndExplainedInEveryLanguage()
        {
            AdminLock[] locks = AdminLocks.Groups.SelectMany(group => group.Locks).ToArray();
            Assert.AreEqual(30, locks.Length);
            Assert.AreEqual(30, locks.Select(entry => entry.Name).Distinct().Count());
            string[] files = Directory.GetFiles(Languages, "*.json");
            Assert.AreEqual(16, files.Length);
            foreach (string file in files)
            {
                Dictionary<string, string> texts = Texts(file);
                Assert.AreEqual(2, Regex.Matches(texts["settings.admin.lock.on"], @"\{\d\}").Count, file);
                foreach (AdminLock entry in locks)
                {
                    Assert.IsTrue(texts.ContainsKey(entry.TitleKey), file + " " + entry.TitleKey);
                    Assert.IsTrue(texts.ContainsKey("settings.admin.lock." + entry.Name + ".on"), file + " " + entry.Name);
                    Assert.IsTrue(entry.OldTitleKey == null || texts.ContainsKey(entry.OldTitleKey), file + " " + entry.OldTitleKey);
                    if (file.EndsWith("en.json", System.StringComparison.Ordinal))
                    {
                        StringAssert.StartsWith("Lock ", texts[entry.TitleKey]);
                    }
                }
            }
        }

        [Test]
        public void EveryLockNamesThePermissionTheServerAsksFor()
        {
            foreach (AdminLock entry in AdminLocks.Groups.SelectMany(group => group.Locks))
            {
                Assert.AreEqual(entry.Name == "lockHeadlessAudio" ? "basis.moderation.headlessaudio" : "basis.moderation.globallock", entry.Node, entry.Name);
            }
        }

        [Test]
        public void WhoeverIsPickedOnThePageIsNeverShared()
        {
            string page = string.Concat(Directory.GetFiles("Packages/com.basis.framework/BasisUI/Menus/Main Menu Providers/SettingsProviderParts/", "AdminPage*.cs").Select(File.ReadAllText));
            foreach (string control in new[] { "person", "uuid", "listed", "dropdown" })
            {
                StringAssert.Contains(control + ".ExcludeFromShare = true;", page);
            }
        }
    }
}
