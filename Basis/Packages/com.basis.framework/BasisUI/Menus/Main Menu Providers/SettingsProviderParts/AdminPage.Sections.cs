using Basis.Network.Core;
using Basis.Scripts.Networking;
using Basis.Scripts.Networking.NetworkedAvatar;
using BasisPermissions;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using UnityEngine;

namespace Basis.BasisUI
{
    internal sealed partial class AdminPage
    {
        // ---- Server ----

        private void BuildServer()
        {
            AddSection(_content, "server", K + "section.server", Needs(Config, PermNodes.ModerationAllowlist), rows =>
            {
                TextRow(rows, AdminConfiguration.ServerName, K + "title.serverName.tooltip", BasisNetworkCommons.ServerInfoNameMaxLength, false);
                TextRow(rows, AdminConfiguration.ServerMotd, K + "title.motd.tooltip", BasisNetworkCommons.ServerInfoMotdMaxLength, true);
                NumberRow(rows, AdminConfiguration.PlayerLimit, K + "title.maxPlayers.tooltip", 1, ushort.MaxValue, 8, 16, 32, 64, 100, 128, 256, 512, 1024, ushort.MaxValue);
                List<string> modes = new(AdminConfiguration.JoinModes);
                ChoiceRow(rows, AdminConfiguration.WhoMayJoin, K + "title.joinRestriction.tooltip", modes, modes.ConvertAll(mode => Get(K + "joinRestriction." + mode + ".tooltip")));
                SearchWords(AdminConfiguration.ServerMotd, "title.motd");
                SearchWords(AdminConfiguration.PlayerLimit, "title.maxPlayers");
                SearchWords(AdminConfiguration.WhoMayJoin, "title.joinRestriction");
                _rows.ForEach(Present);

                Section allowlist = AddSection(rows, "allowlist", K + "title.allowlistEntries", Needs(PermNodes.ModerationAllowlist), BuildAllowlist, false, false, K + "title.allowlistUuid");
                ShowState(allowlist, () => BasisNetworkModeration.ServerAllowlistKnown ? BasisNetworkModeration.ServerAllowlist.Count.ToString() : string.Empty);
            }, true, true, K + "title.serverConfiguration");
        }

        private void SearchWords(AdminField field, params string[] oldKeys)
        {
            Row row = _rows.Find(candidate => candidate.Field == field);
            foreach (string key in oldKeys)
            {
                row.Descriptor.AddSearchWords(K + key);
            }
        }

        private void BuildAllowlist(RectTransform rows)
        {
            Func<string> person = PersonPicker(rows, null);
            RectTransform add = ButtonRow(rows, "AddRow", PermNodes.ModerationAllowlist);
            PlayerModerationTools.RowButton(add, K + "title.addToAllowList", K + "title.addToAllowList.tooltip", () => WithText(person(), BasisNetworkModeration.AddAllowlist));
            PlayerModerationTools.RowButton(add, K + "title.addEveryoneToAllowList", K + "title.addEveryoneToAllowList.tooltip", () =>
                Confirm(K + "title.addEveryoneToAllowList", Get(K + "confirm.addEveryoneToAllowList.body"), K + "title.addToAllowList", BasisNetworkModeration.AddAllowlistEveryone));

            PanelDropdown listed = PanelDropdown.CreateNewEntry(rows);
            listed.ExcludeFromShare = true;
            listed.Descriptor.SetTitle(Get(K + "onTheList"));
            listed.Descriptor.SetTooltip(Get(K + "title.allowlistEntries.tooltip"));
            Listed shown = null;
            _refreshes.Add(() =>
            {
                if (listed == null)
                {
                    return;
                }
                List<string> uuids = new() { string.Empty }, labels = new() { Get(K + "pick") };
                foreach (BasisNetworkModeration.AllowlistEntry entry in BasisNetworkModeration.ServerAllowlist)
                {
                    uuids.Add(entry.Uuid);
                    labels.Add(PersonLabel(entry.DisplayName, entry.Uuid));
                }
                Assign(listed, uuids, labels, ref shown);
            });
            RectTransform remove = ButtonRow(rows, "RemoveRow", PermNodes.ModerationAllowlist);
            // Without a list from the server the person picked above is meant.
            PlayerModerationTools.RowButton(remove, K + "title.removeFromAllowList", K + "title.removeFromAllowList.tooltip", () =>
                WithText(string.IsNullOrEmpty(listed.Value) ? person() : listed.Value, BasisNetworkModeration.RemoveAllowlist));
        }

        private static void WithText(string text, Action<string> action)
        {
            if (!string.IsNullOrWhiteSpace(text))
            {
                action(text.Trim());
            }
        }

        // ---- Picking a person ----

        private sealed class Listed
        {
            public List<string> Values, Labels;
        }

        /// <summary>Gives a list its entries, only when they are not the ones it has: an open list closes over new ones.</summary>
        private static void Assign(PanelDropdown dropdown, List<string> values, List<string> labels, ref Listed shown)
        {
            if (shown != null && Same(shown.Values, values) && Same(shown.Labels, labels))
            {
                return;
            }
            shown = new Listed { Values = values, Labels = labels };
            string picked = dropdown.Value;
            dropdown.AssignEntries(new List<string>(values), new List<string>(labels));
            dropdown.SetValueWithoutNotify(picked != null && values.Contains(picked) ? picked : values.Count > 0 ? values[0] : string.Empty);
        }

        private static bool Same(List<string> a, List<string> b)
        {
            if (a.Count != b.Count)
            {
                return false;
            }
            for (int index = 0; index < a.Count; index++)
            {
                if (a[index] != b[index])
                {
                    return false;
                }
            }
            return true;
        }

        private static string PersonLabel(string name, string uuid)
        {
            string safe = string.IsNullOrEmpty(name) ? null : Basis.Scripts.BasisSdk.Players.BasisRemotePlayer.BuildSafeDisplayName(name);
            string shortened = uuid == null || uuid.Length <= 14 ? uuid : uuid.Substring(0, 6) + "..." + uuid.Substring(uuid.Length - 4);
            return safe == null ? uuid : safe + " (" + shortened + ")";
        }

        private static Dictionary<string, string> PeopleHere()
        {
            Dictionary<string, string> people = new();
            if (BasisNetworkPlayers.Players != null)
            {
                foreach (BasisNetworkPlayer player in BasisNetworkPlayers.Players.Values)
                {
                    if (player.Player != null && !string.IsNullOrEmpty(player.Player.UUID))
                    {
                        people[player.Player.UUID] = player.Player.SafeDisplayName;
                    }
                }
            }
            return people;
        }

        /// <summary>
        /// Everybody who is here, whoever else is given, and a field for an identifier. Never shared: it stands for a person.
        /// </summary>
        private Func<string> PersonPicker(RectTransform rows, Func<IEnumerable<string>> others, Action onPicked = null)
        {
            PanelDropdown person = PanelDropdown.CreateNewEntry(rows);
            person.ExcludeFromShare = true;
            person.Descriptor.SetTitle(Get(K + "person"));
            person.Descriptor.SetTooltip(Get(K + "person.tooltip"));

            PanelTextField uuid = PlayerModerationTools.TextField(rows, "menu.individualPlayer.uuid", "settings.permissions.userUuid.tooltip");
            uuid.ExcludeFromShare = true;
            uuid.Descriptor.AddSearchWords("settings.permissions.userUuid", K + "title.allowlistUuid");
            uuid.Descriptor.SearchStandIn = person.Descriptor;
            _gates.Add(new Gate { Object = uuid.gameObject, When = () => person.Value == Typed });

            Listed shown = null;
            string start = SettingsProviderAdminTab.SelectedPlayerUuid;
            void List()
            {
                if (person == null)
                {
                    return;
                }
                List<string> values = new() { string.Empty }, labels = new() { Get(K + "pick") };
                Dictionary<string, string> here = PeopleHere();
                foreach (KeyValuePair<string, string> pair in here)
                {
                    values.Add(pair.Key);
                    labels.Add(PersonLabel(pair.Value, pair.Key));
                }
                if (others != null)
                {
                    foreach (string other in others())
                    {
                        if (!here.ContainsKey(other))
                        {
                            values.Add(other);
                            labels.Add(other);
                        }
                    }
                }
                values.Add(Typed);
                labels.Add(Get("settings.moderator.byUuid"));
                Assign(person, values, labels, ref shown);
            }
            List();
            if (!string.IsNullOrEmpty(start))
            {
                bool known = person.Entries.Contains(start);
                person.SetValueWithoutNotify(known ? start : Typed);
                uuid.SetValueWithoutNotify(known ? string.Empty : start);
            }
            _refreshes.Add(List);
            person.OnValueChanged += _ =>
            {
                ApplyGates();
                PanelElementDescriptor.RebuildLayoutChain(rows, _content);
                onPicked?.Invoke();
            };
            uuid.OnValueChanged += _ => onPicked?.Invoke();
            return () => person.Value == Typed ? uuid.Value : person.Value;
        }

        // ---- Locks ----

        private void BuildLocks()
        {
            List<PanelToggle> added = new();
            int CountAdded() => added.FindAll(toggle => toggle != null && toggle.Value).Count;
            bool packages = SettingsProviderAdminTab.LockSectionBuilders.Count > 0;
            string Locked(int count) => count > 0 ? BasisLocalization.Get(K + "locked", count) : string.Empty;

            Section all = AddSection(_content, "locks", K + "section.locks", Needs(Lock, PermNodes.ModerationHeadlessAudio), groups =>
            {
                foreach ((string name, AdminLock[] locks) in AdminLocks.Groups)
                {
                    bool media = name == AdminLocks.Media;
                    Section group = AddSection(groups, "locks." + name, K + "locks." + name, () => Array.Exists(locks, entry => Has(entry.Node)), rows =>
                    {
                        foreach (AdminLock entry in locks)
                        {
                            PanelToggle toggle = LiveSwitch(rows, entry.TitleKey, entry.Tooltip, entry.Node, entry.Get, entry.Send);
                            if (entry.OldTitleKey != null)
                            {
                                toggle.Descriptor.AddSearchWords(entry.OldTitleKey);
                            }
                        }
                        if (media)
                        {
                            BuildPackageLocks(rows, added);
                        }
                    }, false, false, name == "photos" ? new[] { K + "title.cameraPhotoMetadata" } : Array.Empty<string>());
                    if (media && packages)
                    {
                        // Only the package knows whether its own switch is on, and the count is to be right before the group opens.
                        group.Header.BuildDeferredContent();
                    }
                    ShowState(group, () => Locked(AdminLocks.CountOn(locks) + (media ? CountAdded() : 0)));
                }
            }, true, false, K + "title.globalContentLocks");
            ShowState(all, () =>
            {
                int count = CountAdded();
                foreach ((string _, AdminLock[] locks) in AdminLocks.Groups)
                {
                    count += AdminLocks.CountOn(locks);
                }
                return Locked(count);
            });
        }

        private void BuildPackageLocks(RectTransform rows, List<PanelToggle> added)
        {
            int first = rows.childCount;
            foreach (Action<RectTransform> builder in SettingsProviderAdminTab.LockSectionBuilders)
            {
                try
                {
                    builder?.Invoke(rows);
                }
                catch (Exception exception)
                {
                    BasisDebug.LogError($"[Admin] lock section builder failed: {exception}");
                }
            }
            for (int index = first; index < rows.childCount; index++)
            {
                foreach (PanelToggle toggle in rows.GetChild(index).GetComponentsInChildren<PanelToggle>(true))
                {
                    added.Add(toggle);
                    toggle.OnValueChanged += _ => MarkStale();
                }
            }
        }

        // ---- Limits ----

        private void BuildLimits()
        {
            AddSection(_content, "limits", K + "section.limits", Needs(Lock), rows =>
            {
                SliderRow(rows, AdminConfiguration.MinHeight, K + "minAvatarHeight.tooltip", 0.1f, 10f, 2, ValueDisplayMode.Meters);
                SliderRow(rows, AdminConfiguration.MaxHeight, K + "maxAvatarHeight.tooltip", 0.1f, 100f, 2, ValueDisplayMode.Meters);
                SliderRow(rows, AdminConfiguration.MicrophoneRange, K + "maxMicrophoneRange.tooltip", 1f, 200f, 0, ValueDisplayMode.Meters);
                SliderRow(rows, AdminConfiguration.HearingRange, K + "maxHearingRange.tooltip", 1f, 200f, 0, ValueDisplayMode.Meters);
                ChoiceRow(rows, AdminConfiguration.ImageResolution, K + "title.imageMaxResolution.tooltip", Range(BasisNetworkModeration.MinImageMaxResolutionK, BasisNetworkModeration.MaxImageMaxResolutionK));
                NumberRow(rows, AdminConfiguration.ClipSize, K + "title.videoClipMaxSize.tooltip", BasisNetworkModeration.MinVideoClipMaxMegabytes, BasisNetworkModeration.MaxVideoClipMaxMegabytes, 16, 32, 64, 96, 128, 256, 512, 768, 1024);
                ChoiceRow(rows, AdminConfiguration.ClipsPerPlayer, K + "title.videoClipMaxPerPlayer.tooltip", Range(BasisNetworkModeration.MinVideoClipMaxPerPlayer, BasisNetworkModeration.MaxVideoClipMaxPerPlayer));
                LiveSwitch(rows, K + "title.keepSharedMediaOnLeave", Get(K + "title.keepSharedMediaOnLeave.tooltip"), Lock,
                    () => BasisNetworkModeration.GlobalKeepSharedMediaOnLeave, _ => BasisNetworkModeration.GlobalToggleKeepSharedMediaOnLeave());
                NumberRow(rows, AdminConfiguration.Orbs, K + "title.maxContentSpheresPerPlayer.description", 1, int.MaxValue, 1, 2, 4, 8, 16, 32, 64, 128);
                NumberRow(rows, AdminConfiguration.OrbStay, K + "title.contentSphereLeaveTimeout.description", 0, int.MaxValue, 0, 10, 30, 60, 120, 300, 600, 1800, 3600);
                NumberRow(rows, AdminConfiguration.OrbVanish, K + "title.contentSphereDeletionTimer.description", 0, int.MaxValue, 0, 60, 300, 600, 1800, 3600);
                SearchWords(AdminConfiguration.Orbs, "title.maxContentSpheresPerPlayer");
                SearchWords(AdminConfiguration.OrbStay, "title.contentSphereLeaveTimeout");
                SearchWords(AdminConfiguration.OrbVanish, "title.contentSphereDeletionTimer");
            }, false, false, K + "title.avatarLimits", K + "title.resourceLimits", K + "title.voiceAudioLimits");
        }

        private static List<string> Range(int first, int last)
        {
            List<string> values = new();
            for (int value = first; value <= last; value++)
            {
                values.Add(value.ToString(CultureInfo.InvariantCulture));
            }
            return values;
        }

        // ---- Movement ----

        private void BuildMovement()
        {
            const string Info = K + "title.locomotionPolicy.description";
            Section section = AddSection(_content, "movement", K + "section.movement", Needs(Lock), rows =>
            {
                SwitchRow(rows, AdminConfiguration.JumpOn, Info);
                SliderRow(rows, AdminConfiguration.Jump, null, 0f, 5f, 2, ValueDisplayMode.Meters);
                SwitchRow(rows, AdminConfiguration.WalkOn, Info);
                SliderRow(rows, AdminConfiguration.Walk, null, 0f, 15f, 2, ValueDisplayMode.Raw);
                SwitchRow(rows, AdminConfiguration.RunOn, Info);
                SliderRow(rows, AdminConfiguration.Run, null, 0f, 20f, 2, ValueDisplayMode.Raw);
                SwitchRow(rows, AdminConfiguration.GravityOn, Info);
                SliderRow(rows, AdminConfiguration.Gravity, null, 0f, 50f, 2, ValueDisplayMode.Raw);
                ChoiceRow(rows, AdminConfiguration.MovementMode, Info, Range(0, PlayerModerationTools.BuildLocomotionModeEntries().Count - 1));
            }, false, false, K + "title.locomotionPolicy");
            section.Header.Descriptor.SetTooltip(Get(Info));
        }

        // ---- Default library ----

        // Modes mirror BundledContentHolder.Mode (Avatar=0, World=1, Prop=2).
        private static readonly string[] s_libraryTypes = { "avatar", "world", "prop" };

        private void BuildLibrary()
        {
            AddSection(_content, "library", K + "title.defaultLibrary", Needs(Config), rows =>
            {
                PanelTextField urlField = PlayerModerationTools.TextField(rows, K + "title.beeUrl", K + "title.beeUrl.tooltip");
                PanelTextField passwordField = PlayerModerationTools.TextField(rows, K + "title.password", K + "title.password.tooltip");
                PanelDropdown type = PanelDropdown.CreateNewEntry(rows);
                type.Descriptor.SetTitle(Get(K + "title.type"));
                type.Descriptor.SetTooltip(Get(K + "title.type.tooltip"));
                type.AssignLocalizedEntries(new List<string>(s_libraryTypes), new List<string>(Array.ConvertAll(s_libraryTypes, name => K + "title.type." + name)),
                    new List<string>(Array.ConvertAll(s_libraryTypes, name => K + "title.type." + name + ".tooltip")));
                type.SetValueWithoutNotify(s_libraryTypes[0]);

                RectTransform row = ButtonRow(rows, "LibraryRow", Config);
                PlayerModerationTools.RowButton(row, K + "title.addToServerDefaults", K + "title.addToServerDefaults.tooltip", () => _ = AddToLibrary(urlField.Value, passwordField.Value, type));
                PlayerModerationTools.RowButton(row, K + "title.removeFromServerDefaults", K + "title.removeFromServerDefaults.tooltip", () => RemoveFromLibrary(urlField.Value));
            });
        }

        private static async Task AddToLibrary(string rawUrl, string rawPassword, PanelDropdown type)
        {
            if (string.IsNullOrWhiteSpace(rawUrl))
            {
                BasisDebug.LogError("Default library URL is empty.");
                return;
            }
            // A pasted share link carries its password behind the address.
            InputValidation.SplitUrlFragmentPassword(rawUrl, rawPassword ?? string.Empty, out string url, out string password);

            BundledContentHolder.Mode detected;
            try
            {
                detected = (await LibraryProvider.TryDetectModeFromUrl(url, password)).Mode;
            }
            catch (Exception exception)
            {
                BasisDebug.LogWarning($"Default library mode detection failed: {exception.Message}");
                detected = BundledContentHolder.Mode.Legacy;
            }
            int mode = detected switch
            {
                BundledContentHolder.Mode.Avatar => 0,
                BundledContentHolder.Mode.World => 1,
                BundledContentHolder.Mode.Prop => 2,
                _ => type != null ? Math.Max(0, Array.IndexOf(s_libraryTypes, type.Value)) : 0,
            };
            if (type != null)
            {
                type.SetValueWithoutNotify(s_libraryTypes[mode]);
            }
            Confirm(K + "confirm.addDefaultLibrary.title", BasisLocalization.Get(K + "confirm.addDefaultLibrary.body", Get(K + "title.type." + s_libraryTypes[mode])),
                K + "confirm.addDefaultLibrary.confirm", () => BasisNetworkModeration.AddDefaultLibraryItem((byte)mode, url, password));
        }

        private static void RemoveFromLibrary(string rawUrl)
        {
            if (string.IsNullOrWhiteSpace(rawUrl))
            {
                BasisDebug.LogError("Default library URL is empty.");
                return;
            }
            InputValidation.SplitUrlFragmentPassword(rawUrl, string.Empty, out string url, out _);
            Confirm(K + "confirm.removeDefaultLibrary.title", BasisLocalization.Get(K + "confirm.removeDefaultLibrary.body", url),
                K + "confirm.removeDefaultLibrary.confirm", () => BasisNetworkModeration.RemoveDefaultLibraryItem(url), destructive: true);
        }

        // ---- Advanced ----

        private void BuildAdvanced()
        {
            AddSection(_content, "advanced", "ui.advanced", Needs(Lock, Voice, Config, PermNodes.AdminLogs), groups =>
            {
                AddSection(groups, "voice", K + "section.voice", Needs(Lock, Voice), BuildVoice, false, false, K + "title.voiceAudioLimits");
                AddSection(groups, "rates", K + "section.rates", Needs(Lock), BuildRates, false, false, K + "title.avatarReductionSystem");
                AddSection(groups, "pictures", K + "title.imageBandwidth", Needs(Lock), rows =>
                {
                    NumberRow(rows, AdminConfiguration.ImageUpload, K + "title.imageUploadMbps.description", 0, int.MaxValue, 0, 10, 20, 50, 100, 200, 500, 1000);
                    NumberRow(rows, AdminConfiguration.ImageDownload, K + "title.imageDownloadMbps.description", 0, int.MaxValue, 0, 10, 20, 50, 100, 200, 500, 1000);
                    NumberRow(rows, AdminConfiguration.ImageEnforcement, K + "title.imageEnforcementPercent.description", 100, 1000, 100, 125, 150, 200, 300, 500, 1000);
                });
                AddSection(groups, "protection", K + "title.networkProtection", Needs(Config), null, BuildProtection, false, false, Array.Empty<string>());
                AddSection(groups, "logs", K + "title.serverLogs", Needs(Lock, PermNodes.AdminLogs), rows =>
                {
                    LiveSwitch(rows, K + "title.crashReporting", Get(K + "title.crashReporting.tooltip"), Lock, () => BasisNetworkModeration.CrashReportingEnabled, BasisNetworkModeration.SetGlobalCrashReporting);
                    RectTransform row = ButtonRow(rows, "LogRow", PermNodes.AdminLogs);
                    PlayerModerationTools.RowButton(row, K + "title.requestAllLogs", K + "title.requestAllLogs.tooltip", BasisNetworkModeration.RequestAllLogs);
                    PlayerModerationTools.RowButton(row, K + "title.resetAllLogs", K + "title.resetAllLogs.tooltip", () =>
                        Confirm(K + "title.resetAllLogs", Get(K + "confirm.resetAllLogs.body"), "library.delete", BasisNetworkModeration.DeleteAllLogs, destructive: true));
                });
            }, true);
        }

        private void BuildVoice(RectTransform rows)
        {
            SliderRow(rows, AdminConfiguration.PacketLoss, K + "opusFecLoss.tooltip", 0f, 100f, 0, ValueDisplayMode.PercentageAsSet);
            SwitchRow(rows, AdminConfiguration.BitrateOn, K + "opusBitrate.override.tooltip");
            SliderRow(rows, AdminConfiguration.Bitrate, K + "opusBitrate.tooltip", 6000f, 128000f, 0, ValueDisplayMode.Compact);
            ChoiceRow(rows, AdminConfiguration.PacketLength, K + "opusFrameDuration.tooltip", new List<string> { "20", "40" }, new List<string> { Get(K + "opusFrameDuration.20.tooltip"), Get(K + "opusFrameDuration.40.tooltip") });
            SearchWords(AdminConfiguration.PacketLoss, "opusFecLoss");
            SearchWords(AdminConfiguration.PacketLength, "opusFrameDuration");
        }

        private void BuildRates(RectTransform rows)
        {
            void Single(AdminField field, string tooltipKey, params double[] steps) =>
                NumberRow(rows, field, Get(K + "title." + tooltipKey + ".description"), 0, float.MaxValue, false, _ => steps);

            NumberRow(rows, AdminConfiguration.SendInterval, K + "title.defaultSendIntervalMs.description", 1, int.MaxValue, 10, 20, 33, 50, 66, 100, 200);
            NumberRow(rows, AdminConfiguration.BaseMultiplier, K + "title.baseMultiplier.description", 1, int.MaxValue, 1, 2, 3, 4, 5);
            Single(AdminConfiguration.IncreaseRate, "distanceIncreaseRate", 0, 0.001, 0.002, 0.005, 0.01, 0.02, 0.05);
            Single(AdminConfiguration.SlowestRate, "slowestSendRateNewJoins", 0.5, 1, 2, 2.55, 5);
            Single(AdminConfiguration.HighDistance, "highQualityDistanceM", 5, 10, 15, 20, 30, 50);
            Single(AdminConfiguration.MediumDistance, "mediumQualityDistanceM", 10, 20, 30, 40, 60, 100);
            Single(AdminConfiguration.LowDistance, "lowQualityDistanceM", 20, 40, 60, 80, 100, 200);
            LiveSwitch(rows, K + "title.avatarBundleCompression", Get(K + "title.avatarBundleCompression.description"), Lock,
                () => BasisNetworkModeration.ServerEnableAvatarBundleCompression, on => AdminConfiguration.SendRateSwitches(on, BasisNetworkModeration.ServerEnableBSRProfiling));
            NumberRow(rows, AdminConfiguration.BundleMessages, K + "title.bundleMinMessages.description", 1, int.MaxValue, 1, 2, 4, 8, 16);
            NumberRow(rows, AdminConfiguration.BundleBytes, K + "title.bundleMinBytes.description", 0, int.MaxValue, 0, 64, 128, 256, 512, 1024);
            LiveSwitch(rows, K + "title.bsrProfiling", Get(K + "title.bsrProfiling.description"), Lock,
                () => BasisNetworkModeration.ServerEnableBSRProfiling, on => AdminConfiguration.SendRateSwitches(BasisNetworkModeration.ServerEnableAvatarBundleCompression, on));
            // The server keeps the opposite.
            LiveSwitch(rows, K + "title.remoteEndEffectorIK", Get(K + "title.remoteEndEffectorIK.tooltip"), Lock,
                () => !BasisNetworkModeration.GlobalEndEffectorIKDisabled, _ => BasisNetworkModeration.GlobalToggleEndEffectorIK());
        }

        // ---- Network protection ----

        /// <summary>One group of the server's settings at a time, all of them made so that the search finds them.</summary>
        private IEnumerator BuildProtection(RectTransform rows)
        {
            PanelElementDescriptor info = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, rows);
            PanelDropdown group = PanelDropdown.CreateNewEntry(rows);
            group.Descriptor.SetTitle(Get(K + "group"));
            group.Descriptor.SetTooltip(Get(K + "networkProtection.description"));
            HashSet<string> made = new();
            Listed shown = null;
            bool building = false;

            void ShowGroups()
            {
                List<BasisProtectionSettings.Info> settings = BasisNetworkModeration.ServerProtectionSettings;
                info.SetDescription(Get(settings.Count == 0 ? K + "networkProtection.empty" : K + "networkProtection.description"));
                List<string> groups = new();
                foreach (BasisProtectionSettings.Info setting in settings)
                {
                    if (!groups.Contains(setting.Group))
                    {
                        groups.Add(setting.Group);
                    }
                }
                group.gameObject.SetActive(groups.Count > 0);
                Assign(group, groups, groups, ref shown);
            }

            void Make(BasisProtectionSettings.Info setting)
            {
                string own = setting.Group;
                double min = setting.Min, max = setting.Max;
                string range = " (" + AdminConfiguration.Plain(AdminConfiguration.Text(min)) + " - " + AdminConfiguration.Plain(AdminConfiguration.Text(max)) + ")";
                Row row = NumberRow(rows, AdminConfiguration.Protection(setting), setting.Description + range, min, max, setting.WholeNumber, now =>
                {
                    List<double> steps = new(AdminSteps.Around(now)) { min, max };
                    return steps.ToArray();
                });
                _gates.Find(gate => gate.Object == row.Descriptor.gameObject).When = () => group.Value == own;
                row.Descriptor.SearchStandIn = group.Descriptor;
                Present(row);
            }

            IEnumerator MakeMissing()
            {
                building = true;
                foreach (BasisProtectionSettings.Info setting in new List<BasisProtectionSettings.Info>(BasisNetworkModeration.ServerProtectionSettings))
                {
                    if (made.Add(setting.Key))
                    {
                        Make(setting);
                        yield return null;
                    }
                }
                building = false;
            }

            ShowGroups();
            group.OnValueChanged += _ =>
            {
                ApplyGates();
                PanelElementDescriptor.RebuildLayoutChain(rows, _content);
            };
            // The list comes from the server, and may come after the page.
            _refreshes.Add(() =>
            {
                if (group == null)
                {
                    return;
                }
                ShowGroups();
                if (!building && isActiveAndEnabled && BasisNetworkModeration.ServerProtectionSettings.Exists(setting => !made.Contains(setting.Key)))
                {
                    StartCoroutine(MakeLate());
                }
            });

            IEnumerator MakeLate()
            {
                yield return MakeMissing();
                PanelElementDescriptor.RebuildLayoutChain(rows, _content);
            }

            IEnumerator first = MakeMissing();
            while (first.MoveNext())
            {
                yield return null;
            }
        }
    }
}
