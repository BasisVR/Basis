using System.Collections.Generic;
using Basis.BasisUI;
using Basis.Scripts.TransformBinders.BoneControl;
using NUnit.Framework;
namespace Basis.Tests.Devices
{
    /// <summary>Every body part has its own saved values, and a share from before they moved still finds them.</summary>
    public class BasisBodyPartSettingsTests
    {
        private const string Old = "settings.tab.bodytracking";

        private static IEnumerable<string> Keys(BasisBoneTrackedRole role)
        {
            SettingsProviderBodyParts.Bindings part = SettingsProviderBodyParts.Find(role);
            yield return part.Calibration.BindingKey;
            yield return part.SmoothRotation.BindingKey;
            yield return part.AdaptiveRotation.BindingKey;
            yield return part.RegionScale.BindingKey;
            if (part.SmoothPosition != null)
            {
                yield return part.SmoothPosition.BindingKey;
                yield return part.AdaptivePosition.BindingKey;
            }
        }

        [Test]
        public void EveryPartHasValuesOfItsOwn()
        {
            HashSet<string> seen = new HashSet<string>();
            foreach (BasisBoneTrackedRole role in SettingsProviderBodyParts.All)
            {
                string side = role.ToString().ToLowerInvariant().TrimEnd('s');
                foreach (string key in Keys(role))
                {
                    Assert.IsTrue(seen.Add(key), key);
                    StringAssert.Contains(role == BasisBoneTrackedRole.Hips ? "hips" : side, key);
                }
            }
            // 14 to allow at calibration, 48 filters, 14 sizes of a drawing.
            Assert.AreEqual(76, seen.Count);
        }

        [Test]
        public void OldSharesOfAPartOrOfSmoothingFindTheNewPage()
        {
            List<string> keys = new List<string> { BasisSettingsDefaults.GizmoCalibrationSpheres.BindingKey };
            foreach (BasisBoneTrackedRole role in SettingsProviderBodyParts.All)
            {
                keys.AddRange(Keys(role));
            }
            foreach (string key in keys)
            {
                Assert.IsTrue(BasisMovedSettings.TryFollow(Old, key, out string tab, out string now), key);
                Assert.AreEqual(SettingsProviderTrackerSettings.TabKey, tab);
                Assert.AreEqual(key, now);
            }
        }

        [TestCase("#settings.bodyTracking.section.filter", "#trackerLinking.group.trackersDevices")]
        [TestCase("#settings.bodyTracking.section.filter>settings.smoothing.fine", "#trackerLinking.group.trackersDevices")]
        [TestCase("#settings.bodyTracking.section.filter>settings.smoothing.parts", "#trackerLinking.parts.title")]
        [TestCase("#ui.advanced>settings.bodyTracking.section.filter", "#trackerLinking.group.trackersDevices")]
        [TestCase("bodysmoothingprofile", "#trackerLinking.group.trackersDevices")]
        [TestCase("!fbikmincutoff.steadiness", "#trackerLinking.group.trackersDevices")]
        [TestCase("fbiksmoothpresethands_v2", "#trackerLinking.group.trackersDevices")]
        [TestCase("fbiksmoothpresetfeet_v2", "bodysmoothpresetleftfoot")]
        [TestCase("fbiksmoothpresetshoulders", "bodysmoothpresetleftshoulder")]
        [TestCase("fbiksmoothstrengthelbows", "bodysmoothamountleftlowerarm")]
        [TestCase("!fbiksmoothmincutoffknees.steadiness", "!bodysmoothmincutoffleftlowerleg.steadiness")]
        [TestCase("!fbiksmoothmincutoffhips.steadiness", "!bodysmoothmincutoffhips.steadiness")]
        [TestCase("fbikarmswivelsmoothtime", "fbikarmswivelsmoothtimeleft")]
        [TestCase("#ui.advanced>settings.bodyTracking.section.perBone.title", "#trackerLinking.parts.title")]
        [TestCase("selectedbone", "#trackerLinking.parts.title")]
        public void OldSharesOfASectionFindTheNewOne(string key, string expected)
        {
            Assert.IsTrue(BasisMovedSettings.TryFollow(Old, key, out string tab, out string now));
            Assert.AreEqual(SettingsProviderTrackerSettings.TabKey, tab);
            Assert.AreEqual(expected, now);
        }

        [TestCase(Old, "#ui.advanced>settings.bodyTracking.section.arms", "#settings.bodyTracking.section.arms")]
        [TestCase(Old, "#settings.bodyTracking.advanced>settings.bodyTracking.section.arms>settings.ik.arms.reach", "#settings.bodyTracking.section.arms>settings.ik.arms.reach")]
        [TestCase(SettingsProviderTrackerSettings.TabKey, "#ui.advanced", "#trackerLinking.pairs")]
        [TestCase(SettingsProviderTrackerSettings.TabKey, "#trackerLinking.advanced>trackerLinking.feel", "#trackerLinking.pairs>trackerLinking.feel")]
        [TestCase(SettingsProviderTrackerSettings.TabKey, "#settings.bodyTracking.section.filter", "#trackerLinking.group.trackersDevices")]
        [TestCase(SettingsProviderTrackerSettings.TabKey, "#settings.smoothing.all>settings.smoothing.fine", "#trackerLinking.group.trackersDevices")]
        [TestCase(SettingsProviderTrackerSettings.TabKey, "fbiksmoothpresetfeet_v2", "bodysmoothpresetleftfoot")]
        [TestCase(SettingsProviderTrackerSettings.TabKey, "#settings.bodyTracking.section.filter>settings.smoothing.parts", "#trackerLinking.parts.title")]
        [TestCase(SettingsProviderTrackerSettings.TabKey, "#trackerLinking.group.trackersDevices>trackerLinking.devices.ignoreOnly", "#trackerLinking.deviceOverrides.ignore")]
        [TestCase(SettingsProviderTrackerSettings.TabKey, "#trackerLinking.devices.ignoreOnly>trackerLinking.deviceOverrides.parts.pose", "#trackerLinking.deviceOverrides.parts.pose")]
        public void SharesFromSectionsThatMovedOnThePageFindThem(string tab, string key, string expected)
        {
            Assert.IsTrue(BasisMovedSettings.TryFollow(tab, key, out string sameTab, out string now));
            Assert.AreEqual(tab, sameTab);
            Assert.AreEqual(expected, now);
        }

        [TestCase("#settings.graphics.group.limits>settings.perf.contentTags.title", "#settings.perf.contentTags.title")]
        [TestCase("#settings.perf.contentTags.title>settings.perf.contentTags.custom.title", "#settings.perf.contentTags.title>settings.perf.contentTags.custom.title")]
        public void SharesOfTheContentTagsLeadToTheDownloadsPage(string key, string expected)
        {
            Assert.IsTrue(BasisMovedSettings.TryFollow("settings.tab.graphics", key, out string tab, out string now));
            Assert.AreEqual("settings.tab.downloadsurls", tab);
            Assert.AreEqual(expected, now);
        }

        [TestCase("settings.tab.graphics", "#settings.graphics.group.limits")]
        [TestCase(Old, "#ui.advanced")]
        [TestCase(SettingsProviderTrackerSettings.TabKey, "#trackerLinking.pairs")]
        [TestCase(Old, "sitstand")]
        [TestCase(Old, "")]
        [TestCase("settings.tab.graphics", "fbiksmoothingstrength")]
        public void OtherSharesStayWhereTheyAre(string tab, string key)
        {
            Assert.IsFalse(BasisMovedSettings.TryFollow(tab, key, out string sameTab, out string sameKey));
            Assert.AreEqual(tab, sameTab);
            Assert.AreEqual(key, sameKey);
        }
    }
}
