using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Basis.Framework.Tests
{
    /// <summary>
    /// The pages that act on other players, on permissions or on saved data: every control there is either marked with
    /// BasisExactClick (itself or the group it stands in) or named here as harmless.
    /// </summary>
    public class BasisExactClickMarksTests
    {
        public static string Root = "Packages/com.basis.framework/BasisUI/Menus/Main Menu Providers/";

        private const string Kinds = "(?:PanelButton|PanelToggle|PanelDropdown|PanelSlider|PanelTextField)";

        // With or without a variable to hold it; the name before a call that is a declaration is its type.
        private static readonly Regex s_control = new Regex(
            @"(?:\b(\w+) =\s*)?(?<!\w )\b(?:" + Kinds + @"\.Create\w*|CreatePlayerToggle|CreateDebugToggle|NewAction)\((?=([^;]*);)", RegexOptions.CultureInvariant);

        private static readonly Regex s_literal = new Regex("\"([^\"]*)\"", RegexOptions.CultureInvariant);

        private static readonly Regex s_made = new Regex(@"\b" + Kinds + @"\.Create\w*\(", RegexOptions.CultureInvariant);

        private static readonly Regex s_group = new Regex(
            @"(\w+) =\s*(?:PanelElementDescriptor|PanelTabPage)\.Create\w+\(([^;]*);", RegexOptions.CultureInvariant);

        private static readonly Regex s_content = new Regex(@"\b(\w+) = (\w+)(?:\.Descriptor)?\.ContentParent;", RegexOptions.CultureInvariant);

        private static readonly Regex s_parent = new Regex(@"\b(\w+)(?:\.Descriptor)?\.ContentParent|\b(\w+Content|parent|row)\b", RegexOptions.CultureInvariant);

        private static readonly Regex s_mark = new Regex(@"BasisExactClick\.Mark\((\w+)\)", RegexOptions.CultureInvariant);

        [TestCase("SettingsProviderParts/SettingsProviderAdminTab.cs")]
        public void TheWholePageIsMarked(string file)
        {
            string text = File.ReadAllText(Root + file);
            StringAssert.Contains("BasisExactClick.Mark(tab);", text);
            Assert.AreEqual(1, Regex.Matches(text, @"PanelTabPage\.Create\w*\(tabGroup").Count, "every page made in this file is marked");
        }

        [TestCase("AdminPage.cs")]
        [TestCase("AdminPage.Sections.cs")]
        [TestCase("AdminPage.Permissions.cs")]
        public void ItIsOnlyBuiltIntoAMarkedPage(string file)
        {
            Assert.IsFalse(File.ReadAllText(Root + "SettingsProviderParts/" + file).Contains("PanelTabPage.Create"));
            StringAssert.Contains("AddComponent<AdminPage>().Build(tab)", File.ReadAllText(Root + "SettingsProviderParts/SettingsProviderAdminTab.cs"));
        }

        [Test]
        public void TheModeratorToolsStandInAMarkedColumn()
        {
            string tools = File.ReadAllText(Root + "PlayerModerationTools.cs");
            StringAssert.Contains("BasisExactClick.Mark(column);", tools);
            Assert.AreEqual(1, Regex.Matches(tools, @"AddComponent<ModerationColumn>\(\)").Count, "a column is only made where it is marked");
            Assert.IsFalse(Regex.IsMatch(tools, @"PanelTabPage\.Create|DialogBox<"), "no rows outside a column");
            string list = File.ReadAllText(Root + "UserListProvider.Moderation.cs");
            foreach (Match match in Regex.Matches(list, @"(?:CreateTool\(|BuildPackageSections\()(\w+)"))
            {
                Assert.That(match.Groups[1].Value, Is.EqualTo("row").Or.EqualTo("RectTransform").Or.EqualTo("SettingsPackageSlot"));
            }
            StringAssert.Contains("RectTransform row = PanelElementDescriptor.BuildActionRow(_tools.Rect,", list);
        }

        [TestCase("IndividualPlayerProvider.cs", "highlightToggle clearHighlightBtn pinToggle uuidField volumeSlider normalizeToggle muteToggle matchEyeHeightBtn hideAvatarToggle hideChatToggle voiceRangeToggle audioDebugToggle menu.individualPlayer.audioDebug.source menu.individualPlayer.audioDebug.volumeChain settings.developer.audioDebug.ringBuffer settings.developer.audioDebug.jitter menu.individualPlayer.audioDebug.silence menu.individualPlayer.audioDebug.viseme avatarDataDebugToggle menu.individualPlayer.avatarDataDebug.receive menu.individualPlayer.avatarDataDebug.staging menu.individualPlayer.avatarDataDebug.interp menu.individualPlayer.avatarDataDebug.meta toggle")]
        [TestCase("IndividualPlayerProvider.Actions.cs", "toggle button muteBtn pinBtn highlightBtn eyeHeightBtn avatarBtn")]
        [TestCase("SettingsProviderParts/SettingsProviderCilboxPermissions.cs", "modelTriangles modelMemory")]
        [TestCase("SettingsProviderParts/SettingsProviderTrustedUrls.cs", "addField urlButton")]
        [TestCase("SettingsProviderParts/SettingsProviderBackup.cs", "revealButton pathField refreshButton")]
        [TestCase("SettingsProviderParts/SettingsProviderStorage.cs", "avatarDownloadSize maxDownloads maxDiscLoads maxAddressables cacheSizeSlider loadDataButton")]
        [TestCase("SettingsProviderParts/SettingsProviderSpawnAnchors.cs", "target handlesToggle seatToggle positionSnapToggle positionSnapSlider rotationSnapToggle rotationSnapSlider nameField scaleOverrideToggle placeButton addAtPlayerButton fileField folderButton field")]
        [TestCase("SettingsProviderParts/SettingsProviderDeviceOffsets.cs", "slider button")]
        public void EveryControlIsMarkedOrHarmless(string file, string harmless)
        {
            string text = File.ReadAllText(Root + file);
            List<string> known = new List<string>(harmless.Split(' '));
            HashSet<string> marked = new HashSet<string>();
            foreach (Match match in s_mark.Matches(text))
            {
                marked.Add(match.Groups[1].Value);
            }
            Dictionary<string, string> parents = new Dictionary<string, string>();
            foreach (Match match in s_content.Matches(text))
            {
                parents[match.Groups[1].Value] = match.Groups[2].Value;
            }
            foreach (Match match in s_group.Matches(text))
            {
                parents[match.Groups[1].Value] = Parent(match.Groups[2].Value);
            }
            List<string> open = new List<string>();
            int controls = 0;
            foreach (Match match in s_control.Matches(text))
            {
                controls++;
                bool held = match.Groups[1].Success;
                Match literal = s_literal.Match(match.Groups[2].Value);
                string name = held ? match.Groups[1].Value : literal.Success ? literal.Groups[1].Value : "?";
                int end = match.Index + match.Length + match.Groups[2].Length + 1;
                bool own = held && text.IndexOf("BasisExactClick.Mark(" + name + ");", end, System.Math.Min(160, text.Length - end), System.StringComparison.Ordinal) >= 0;
                if (own || Under(Parent(match.Groups[2].Value), parents, marked))
                {
                    continue;
                }
                if (!known.Remove(name))
                {
                    open.Add(name);
                }
            }
            Assert.Greater(controls, 0);
            Assert.IsEmpty(open, "neither marked nor harmless: " + string.Join(" ", open));
        }

        /// <summary>
        /// Every file of the framework's menus that makes a control has been looked at. A new one belongs in the cases above when it acts
        /// on others, on permissions or on saved data. A control added to a file that is only listed here is not noticed.
        /// </summary>
        [TestCase("../..")]
        [TestCase("../../../Mirror")]
        public void EveryFileThatMakesControlsIsKnown(string folder)
        {
            List<string> found = new List<string>();
            foreach (string path in Directory.GetFiles(Root + folder, "*.cs", SearchOption.AllDirectories))
            {
                string name = Path.GetFileName(path);
                if (s_made.IsMatch(File.ReadAllText(path)) && System.Array.IndexOf(s_known, name) < 0)
                {
                    found.Add(name);
                }
            }
            Assert.IsEmpty(found, "new files that make controls: " + string.Join(" ", found));
        }

        private static readonly string[] s_known =
        {
            "AdminPage.Permissions.cs",
            "AdminPage.Sections.cs",
            "AdminPage.cs",
            "BasisColorPickerWindow.cs",
            "BasisDirectConnectionPrompt.cs",
            "BasisFeatureDetectedPrompt.cs",
            "BasisHighPlayerCapPerformanceMode.cs",
            "BasisMenuBase.cs",
            "BasisMenuDialoguePanel.cs",
            "BasisMenuVirtualKeyboardPanel.cs",
            "BasisMenuVirtualKeyboardTextRequest.cs",
            "BasisMirrorPanelProvider.cs",
            "BasisPanelMoveHandle.cs",
            "BasisPanelSearch.cs",
            "BasisPanelSearchPopup.cs",
            "BasisReadoutWindow.cs",
            "CalibrationProvider.cs",
            "IndividualPlayerProvider.Actions.cs",
            "IndividualPlayerProvider.ShortPage.cs",
            "IndividualPlayerProvider.cs",
            "LibraryProvider.cs",
            "LibraryProviderDialogAdd.cs",
            "LibraryProviderDialogCheckForUpdate.cs",
            "LibraryProviderDialogFolder.cs",
            "LibraryProviderDialogFolderItems.cs",
            "LibraryProviderDialogItemDetails.cs",
            "LibraryProviderDialogItemFolders.cs",
            "LibraryProviderDialogLegacyContent.cs",
            "LibraryProviderDialogLoading.cs",
            "LibraryProviderDialogPickVersion.cs",
            "LibraryProviderDialogRemove.cs",
            "LibraryProviderDialogShare.cs",
            "LibraryProviderDialogUnloadContent.cs",
            "LibraryProviderFolders.cs",
            "NotificationProvider.cs",
            "PanelPresetRow.cs",
            "PanelSelectionGroup.cs",
            "PanelTabGroup.cs",
            "PanelVirtualScrollList.cs",
            "PlayerModerationTools.cs",
            "SettingsProvider.ContentTabs.cs",
            "SettingsProvider.cs",
            "SettingsProviderArmsPosture.cs",
            "SettingsProviderBackup.cs",
            "SettingsProviderBodyParts.cs",
            "SettingsProviderCilboxPermissions.cs",
            "SettingsProviderConsoleTab.cs",
            "SettingsProviderContentTags.cs",
            "SettingsProviderControllerConfig.cs",
            "SettingsProviderDeviceList.cs",
            "SettingsProviderDeviceOffsets.cs",
            "SettingsProviderDeviceOverrides.cs",
            "SettingsProviderFrameBottleneck.cs",
            "SettingsProviderGraphics.cs",
            "SettingsProviderGraphicsRows.cs",
            "SettingsProviderIK.cs",
            "SettingsProviderKeyboardBindings.cs",
            "SettingsProviderMicrophoneTest.cs",
            "SettingsProviderNamePlate.cs",
            "SettingsProviderPairTuning.cs",
            "SettingsProviderPerformanceLimits.cs",
            "SettingsProviderPlatform.cs",
            "SettingsProviderRemoteAudio.cs",
            "SettingsProviderSmoothing.cs",
            "SettingsProviderSpawnAnchors.cs",
            "SettingsProviderStorage.cs",
            "SettingsProviderTrackerSettings.cs",
            "SettingsProviderTrustedUrls.cs",
            "SettingsProviderUIStyle.cs",
            "SettingsProviderUnityLighting.cs",
            "UserListProvider.Moderation.cs",
            "UserListProvider.PlayerPage.cs",
            "UserListProvider.cs",
        };

        private static string Parent(string arguments)
        {
            Match match = s_parent.Match(arguments);
            return !match.Success ? "" : match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value;
        }

        private static bool Under(string group, Dictionary<string, string> parents, HashSet<string> marked)
        {
            for (int depth = 0; depth < 8 && !string.IsNullOrEmpty(group); depth++)
            {
                if (marked.Contains(group))
                {
                    return true;
                }
                parents.TryGetValue(group, out group);
            }
            return false;
        }
    }
}
