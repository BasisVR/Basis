using Basis.Network.Core;
using Basis.Scripts.BasisCharacterController;
using Basis.Scripts.Drivers;
using Basis.Scripts.Networking;
using BasisNetworkCore.Security;
using BasisPermissions;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Basis.BasisUI
{
    /// <summary>
    /// The server's configuration as the Admin page edits it: every value with the request it is sent in, the changes that
    /// wait, and the question asked when somebody leaves while some do.
    /// </summary>
    [AutoStaticsCleanup]
    internal static partial class AdminConfiguration
    {
        private const string K = "settings.admin.";
        private const string Config = PermNodes.ConfigurationEditor, Lock = PermNodes.ModerationGlobalLock, Voice = PermNodes.ModerationOpusBitrate;

        // ---- Values as text ----

        internal static string Text(double value) => value.ToString("R", CultureInfo.InvariantCulture);
        internal static string Text(float value) => value.ToString("R", CultureInfo.InvariantCulture);
        internal static string Text(bool value) => value ? AdminField.On : AdminField.Off;

        internal static bool TryNumber(string text, out double value) =>
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && !double.IsNaN(value) && !double.IsInfinity(value);

        private static double Number(string text) => TryNumber(text, out double value) ? value : 0d;
        private static int Whole(string text) => (int)Math.Round(Number(text));

        private static float Single(string text) => float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) ? value : 0f;

        internal static bool SameNumber(string a, string b, int decimals) =>
            TryNumber(a, out double first) && TryNumber(b, out double second) && Math.Round(first, decimals) == Math.Round(second, decimals);

        internal static string Plain(string value) => TryNumber(value, out double number) ? number.ToString("0.######", CultureInfo.InvariantCulture) : value;

        private static Func<string, string> Unit(string unit) => value => Plain(value) + " " + unit;
        private static string Percent(string value) => Plain(value) + "%";
        private static string OnOff(string value) => BasisLocalization.Get(value == AdminField.On ? "ui.option.on" : "ui.option.off");

        // ---- The values ----

        private static AdminField Field(string key, string titleKey, string node, string request, Func<string> server, Func<string, string> format = null)
        {
            AdminField field = new AdminField { Key = key, Title = () => BasisLocalization.Get(K + titleKey), Node = node, Request = request, Server = server };
            if (format != null)
            {
                field.Format = format;
            }
            return field;
        }

        private static AdminField NumberField(string key, string titleKey, string node, string request, Func<double> server, Func<string, string> format = null)
        {
            AdminField field = Field(key, titleKey, node, request, () => Text(server()), format ?? Plain);
            field.Same = (a, b) => TryNumber(a, out double first) && TryNumber(b, out double second) && first == second;
            return field;
        }

        /// <summary>A value the server keeps as a single. Shown and sent as the shortest text that is exactly that single.</summary>
        private static AdminField SingleField(string key, string titleKey, string node, string request, Func<float> server, Func<string, string> format = null, int shownDecimals = -1)
        {
            AdminField field = Field(key, titleKey, node, request, () => Text(server()), format ?? Plain);
            field.Same = shownDecimals < 0
                ? (a, b) => a != null && b != null && Single(a) == Single(b)
                : (a, b) => SameNumber(a, b, shownDecimals);
            return field;
        }

        private static string _serverName, _serverMotd;

        [NoAutoStaticsCleanup] public static readonly AdminField ServerName = TextField("name", "title.serverName", () => _serverName);
        [NoAutoStaticsCleanup] public static readonly AdminField ServerMotd = TextField("motd", "server.motd", () => _serverMotd);

        private static AdminField TextField(string key, string titleKey, Func<string> server)
        {
            return Field(key, titleKey, Config, key, server);
        }

        [NoAutoStaticsCleanup] public static readonly AdminField PlayerLimit = NumberField("peerLimit", "server.playerLimit", Config, "peerLimit", () => BasisNetworkModeration.ServerPeerLimit);

        [NoAutoStaticsCleanup] internal static readonly string[] JoinModes = { "normal", "allowList", "rejoinOnly", "banList" };

        [NoAutoStaticsCleanup] public static readonly AdminField WhoMayJoin = Field("restriction", "server.whoMayJoin", Config, "restriction",
            () => JoinModeName(BasisNetworkModeration.GlobalUserRestrictionMode), value => BasisLocalization.Get(K + "joinRestriction." + value));

        internal static string JoinModeName(BasisUserRestrictionMode mode) => mode switch
        {
            BasisUserRestrictionMode.AllowList => JoinModes[1],
            BasisUserRestrictionMode.RejoinOnly => JoinModes[2],
            BasisUserRestrictionMode.BanList => JoinModes[3],
            _ => JoinModes[0],
        };

        internal static BasisUserRestrictionMode JoinMode(string name) => Array.IndexOf(JoinModes, name) switch
        {
            1 => BasisUserRestrictionMode.AllowList,
            2 => BasisUserRestrictionMode.RejoinOnly,
            3 => BasisUserRestrictionMode.BanList,
            _ => BasisUserRestrictionMode.Normal,
        };

        [NoAutoStaticsCleanup] public static readonly AdminField MinHeight = SingleField("minHeight", "minAvatarHeight", Lock, "height", () => BasisNetworkModeration.ServerMinAvatarEyeHeightMeters, Unit("m"), 2);
        [NoAutoStaticsCleanup] public static readonly AdminField MaxHeight = SingleField("maxHeight", "maxAvatarHeight", Lock, "height", () => BasisNetworkModeration.ServerMaxAvatarEyeHeightMeters, Unit("m"), 2);
        [NoAutoStaticsCleanup] public static readonly AdminField MicrophoneRange = SingleField("microphoneRange", "maxMicrophoneRange", Lock, "ranges", () => BasisNetworkModeration.ServerMaxMicrophoneRangeMeters, Unit("m"), 0);
        [NoAutoStaticsCleanup] public static readonly AdminField HearingRange = SingleField("hearingRange", "maxHearingRange", Lock, "ranges", () => BasisNetworkModeration.ServerMaxHearingRangeMeters, Unit("m"), 0);
        [NoAutoStaticsCleanup] public static readonly AdminField ImageResolution = NumberField("imageResolution", "title.imageMaxResolution", Lock, "imageResolution", () => BasisNetworkModeration.GlobalImageMaxResolutionK, value => value + "K (" + Whole(value) * 1024 + ")");
        [NoAutoStaticsCleanup] public static readonly AdminField ClipSize = NumberField("clipSize", "title.videoClipMaxSize", Lock, "clipSize", () => BasisNetworkModeration.GlobalVideoClipMaxMegabytes, value => Whole(value) == 1024 ? "1 GB" : value + " MB");
        [NoAutoStaticsCleanup] public static readonly AdminField ClipsPerPlayer = NumberField("clipsPerPlayer", "title.videoClipMaxPerPlayer", Lock, "clipsPerPlayer", () => BasisNetworkModeration.GlobalVideoClipMaxPerPlayer);
        [NoAutoStaticsCleanup] public static readonly AdminField Orbs = NumberField("orbs", "limits.orbs", Lock, "orbs", () => BasisNetworkModeration.ServerMaxContentSpheresPerPlayer);
        [NoAutoStaticsCleanup] public static readonly AdminField OrbStay = NumberField("orbStay", "limits.orbStay", Lock, "orbs", () => BasisNetworkModeration.ServerContentSphereLeaveTimeoutSeconds, Unit("s"));
        [NoAutoStaticsCleanup] public static readonly AdminField OrbVanish = NumberField("orbVanish", "limits.orbVanish", Lock, "orbs", () => BasisNetworkModeration.ServerContentSphereDeletionTimerSeconds, value => Whole(value) == 0 ? OnOff(AdminField.Off) : value + " s");

        private static AdminField Rule(string name, BasisLocomotionField bit) =>
            Field(name + "On", "locomotion." + name + ".override", Lock, "movement", () => Text(BasisNetworkModeration.ServerLocomotionPolicy.Has(bit)), OnOff);

        private static AdminField RuleValue(string name, AdminField rule, Func<BasisLocomotionValues, float> server, Func<string, string> format)
        {
            AdminField field = SingleField(name, "locomotion." + name, Lock, "movement", () => server(BasisNetworkModeration.ServerLocomotionPolicy), format, 2);
            field.Switch = rule;
            return field;
        }

        [NoAutoStaticsCleanup] public static readonly AdminField JumpOn = Rule("jumpHeight", BasisLocomotionField.JumpHeight);
        [NoAutoStaticsCleanup] public static readonly AdminField Jump = RuleValue("jumpHeight", JumpOn, policy => policy.JumpHeight, Unit("m"));
        [NoAutoStaticsCleanup] public static readonly AdminField WalkOn = Rule("walkSpeed", BasisLocomotionField.WalkSpeed);
        [NoAutoStaticsCleanup] public static readonly AdminField Walk = RuleValue("walkSpeed", WalkOn, policy => policy.WalkSpeed, Plain);
        [NoAutoStaticsCleanup] public static readonly AdminField RunOn = Rule("runSpeed", BasisLocomotionField.RunSpeed);
        [NoAutoStaticsCleanup] public static readonly AdminField Run = RuleValue("runSpeed", RunOn, policy => policy.RunSpeed, Plain);
        [NoAutoStaticsCleanup] public static readonly AdminField GravityOn = Rule("gravity", BasisLocomotionField.Gravity);
        [NoAutoStaticsCleanup] public static readonly AdminField Gravity = RuleValue("gravity", GravityOn, policy => Mathf.Abs(policy.Gravity), Plain);
        [NoAutoStaticsCleanup] public static readonly AdminField MovementMode = Field("movementMode", "locomotion.mode", Lock, "movement",
            () => ModeIndex(BasisNetworkModeration.ServerLocomotionPolicy).ToString(CultureInfo.InvariantCulture), value => PlayerModerationTools.BuildLocomotionModeEntries()[Whole(value)]);

        /// <summary>0 when the policy leaves the mode alone, else the mode after that first entry.</summary>
        private static int ModeIndex(BasisLocomotionValues policy)
        {
            int mode = policy.Has(BasisLocomotionField.Mode) ? (int)policy.Mode : -1;
            return mode >= 0 && mode <= (int)BasisLocalCharacterDriver.Mode.NoClip ? mode + 1 : 0;
        }

        [NoAutoStaticsCleanup] public static readonly AdminField PacketLoss = NumberField("packetLoss", "voice.packetLoss", Lock, "packetLoss", () => BasisNetworkModeration.GlobalOpusPacketLossPercent, Percent);
        [NoAutoStaticsCleanup] public static readonly AdminField BitrateOn = Field("bitrateOn", "opusBitrate.override", Voice, "bitrate", () => Text(BasisNetworkModeration.GlobalOpusBitrate > 0), OnOff);
        [NoAutoStaticsCleanup] public static readonly AdminField Bitrate = VoiceBitrate();
        [NoAutoStaticsCleanup] public static readonly AdminField PacketLength = NumberField("packetLength", "voice.packetLength", Voice, "packetLength", () => BasisNetworkModeration.GlobalOpusFrameDurationMs, Unit("ms"));

        /// <summary>Where the bitrate slider starts while the server sets none.</summary>
        private const int DefaultBitrate = 32000;

        private static AdminField VoiceBitrate()
        {
            AdminField field = NumberField("bitrate", "opusBitrate", Voice, "bitrate", () => BasisNetworkModeration.GlobalOpusBitrate > 0 ? BasisNetworkModeration.GlobalOpusBitrate : DefaultBitrate, Unit("bit/s"));
            field.Switch = BitrateOn;
            return field;
        }

        [NoAutoStaticsCleanup] public static readonly AdminField SendInterval = NumberField("sendInterval", "title.defaultSendIntervalMs", Lock, "rates", () => BasisNetworkModeration.ServerBSRSMillisecondDefaultInterval, Unit("ms"));
        [NoAutoStaticsCleanup] public static readonly AdminField BaseMultiplier = NumberField("baseMultiplier", "title.baseMultiplier", Lock, "rates", () => BasisNetworkModeration.ServerBSRBaseMultiplier);
        [NoAutoStaticsCleanup] public static readonly AdminField IncreaseRate = SingleField("increaseRate", "title.distanceIncreaseRate", Lock, "rates", () => BasisNetworkModeration.ServerBSRSIncreaseRate);
        [NoAutoStaticsCleanup] public static readonly AdminField SlowestRate = SingleField("slowestRate", "title.slowestSendRateNewJoins", Lock, "rates", () => BasisNetworkModeration.ServerBSRSlowestSendRate);
        [NoAutoStaticsCleanup] public static readonly AdminField HighDistance = SingleField("highDistance", "title.highQualityDistanceM", Lock, "rates", () => BasisNetworkModeration.ServerHighQualityDistance, Unit("m"));
        [NoAutoStaticsCleanup] public static readonly AdminField MediumDistance = SingleField("mediumDistance", "title.mediumQualityDistanceM", Lock, "rates", () => BasisNetworkModeration.ServerMediumQualityDistance, Unit("m"));
        [NoAutoStaticsCleanup] public static readonly AdminField LowDistance = SingleField("lowDistance", "title.lowQualityDistanceM", Lock, "rates", () => BasisNetworkModeration.ServerLowQualityDistance, Unit("m"));
        [NoAutoStaticsCleanup] public static readonly AdminField BundleMessages = NumberField("bundleMessages", "title.bundleMinMessages", Lock, "rates", () => BasisNetworkModeration.ServerAvatarBundleMinMessages);
        [NoAutoStaticsCleanup] public static readonly AdminField BundleBytes = NumberField("bundleBytes", "title.bundleMinBytes", Lock, "rates", () => BasisNetworkModeration.ServerAvatarBundleMinBytes);

        [NoAutoStaticsCleanup] public static readonly AdminField ImageUpload = NumberField("imageUpload", "title.imageUploadMbps", Lock, "imageBandwidth", () => BasisNetworkModeration.ServerImageUploadMegabitsPerSecond, Unit("Mb/s"));
        [NoAutoStaticsCleanup] public static readonly AdminField ImageDownload = NumberField("imageDownload", "title.imageDownloadMbps", Lock, "imageBandwidth", () => BasisNetworkModeration.ServerImageDownloadMegabitsPerSecond, Unit("Mb/s"));
        [NoAutoStaticsCleanup] public static readonly AdminField ImageEnforcement = NumberField("imageEnforcement", "title.imageEnforcementPercent", Lock, "imageBandwidth", () => BasisNetworkModeration.ServerImageEgressEnforcementPercent, Percent);

        private static readonly Dictionary<string, AdminField> _protection = new();

        /// <summary>The server names these settings itself.</summary>
        public static AdminField Protection(BasisProtectionSettings.Info info)
        {
            if (!_protection.TryGetValue(info.Key, out AdminField field))
            {
                string key = info.Key, title = info.Title;
                field = NumberField(key, string.Empty, Config, "protection", () => ProtectionValue(key));
                field.Title = () => title;
                _protection.Add(key, field);
            }
            return field;
        }

        private static double ProtectionValue(string key)
        {
            foreach (BasisProtectionSettings.Info info in BasisNetworkModeration.ServerProtectionSettings)
            {
                if (info.Key == key)
                {
                    return info.Value;
                }
            }
            return 0d;
        }

        // ---- Sending ----

        private static void Send(string request, Func<AdminField, string> value)
        {
            int N(AdminField field) => Whole(value(field));
            float F(AdminField field) => Single(value(field));
            bool B(AdminField field) => value(field) == AdminField.On;

            switch (request)
            {
                case "name":
                    BasisNetworkModeration.SetServerName(value(ServerName) ?? string.Empty);
                    AskInfoAfterSaving(ref _serverName, value(ServerName));
                    break;
                case "motd":
                    BasisNetworkModeration.SetServerMotd(value(ServerMotd) ?? string.Empty);
                    AskInfoAfterSaving(ref _serverMotd, value(ServerMotd));
                    break;
                case "peerLimit":
                    BasisNetworkModeration.SetGlobalPeerLimit(N(PlayerLimit));
                    break;
                case "restriction":
                    BasisNetworkModeration.SetAllowlistMode(JoinMode(value(WhoMayJoin)));
                    break;
                case "height":
                    BasisNetworkModeration.SetGlobalAvatarScaleLimits(F(MinHeight), F(MaxHeight));
                    break;
                case "ranges":
                    BasisNetworkModeration.SetGlobalAudioRangeLimits(F(MicrophoneRange), F(HearingRange));
                    break;
                case "imageResolution":
                    BasisNetworkModeration.SetGlobalImageMaxResolution(N(ImageResolution));
                    break;
                case "clipSize":
                    BasisNetworkModeration.SetGlobalVideoClipMaxMegabytes(N(ClipSize));
                    break;
                case "clipsPerPlayer":
                    BasisNetworkModeration.SetGlobalVideoClipMaxPerPlayer(N(ClipsPerPlayer));
                    break;
                case "orbs":
                    BasisNetworkModeration.SetGlobalResourceLimits(N(Orbs), N(OrbStay), N(OrbVanish));
                    break;
                case "movement":
                    BasisNetworkModeration.SetGlobalLocomotionPolicy(PlayerModerationTools.ComposeLocomotionValues(
                        B(JumpOn), F(Jump), B(WalkOn), F(Walk), B(RunOn), F(Run), N(MovementMode), B(GravityOn), F(Gravity)));
                    break;
                case "packetLoss":
                    BasisNetworkModeration.SetGlobalOpusPacketLoss(N(PacketLoss));
                    break;
                case "bitrate":
                    BasisNetworkModeration.SetGlobalOpusBitrate(B(BitrateOn) ? N(Bitrate) : 0);
                    break;
                case "packetLength":
                    BasisNetworkModeration.SetGlobalOpusFrameDuration(N(PacketLength));
                    break;
                case "rates":
                    SendRates(value, BasisNetworkModeration.ServerEnableAvatarBundleCompression, BasisNetworkModeration.ServerEnableBSRProfiling);
                    break;
                case "imageBandwidth":
                    BasisNetworkModeration.SetGlobalImageBandwidth(N(ImageUpload), N(ImageDownload), N(ImageEnforcement));
                    break;
                case "protection":
                    List<KeyValuePair<string, double>> changes = new();
                    foreach (AdminPendingChanges.Change change in Changes.All)
                    {
                        if (change.Field.Request == request && change.Sent)
                        {
                            changes.Add(new KeyValuePair<string, double>(change.Field.Key, Number(change.Value)));
                        }
                    }
                    BasisNetworkModeration.SetProtectionSettings(changes);
                    break;
            }
        }

        private static void SendRates(Func<AdminField, string> value, bool compression, bool profiling)
        {
            BasisNetworkModeration.SetGlobalReductionSettings(Whole(value(SendInterval)), Whole(value(BaseMultiplier)), Single(value(IncreaseRate)), Single(value(SlowestRate)),
                Single(value(HighDistance)), Single(value(MediumDistance)), Single(value(LowDistance)), compression, Whole(value(BundleMessages)), Whole(value(BundleBytes)), profiling);
        }

        /// <summary>The two switches of that request act at once, and take nothing along that waits.</summary>
        public static void SendRateSwitches(bool compression, bool profiling) => SendRates(field => field.Server(), compression, profiling);

        // ---- Name and message of the day, which the server only tells whoever asks ----

        private const float AnswerAfterSaving = 1f;
        private static float _askInfoAt;
        private static bool _asking;

        private static void AskInfoAfterSaving(ref string known, string value)
        {
            if (known == null)
            {
                // This server never told us, so there is nothing to compare with later.
                known = value;
            }
            _askInfoAt = Time.realtimeSinceStartup + AnswerAfterSaving;
        }

        public static async Task ReadServerInfo()
        {
            string ip = BasisNetworkManagement.Ip;
            ushort port = BasisNetworkManagement.Port;
            if (_asking || !BasisNetworkManagement.IsInitialized || string.IsNullOrEmpty(ip) || port == 0)
            {
                return;
            }
            _asking = true;
            try
            {
                using CancellationTokenSource cancel = new CancellationTokenSource(3500);
                ConnectionTarget target = new ConnectionTarget(BasisNetworkStackRegistry.LiteNetLibId, $"{ip}:{port}");
                target.Set(ConnectionTarget.Keys.Address, ip);
                target.Set(ConnectionTarget.Keys.Port, port.ToString(CultureInfo.InvariantCulture));
                ServerProbeResult result = await BasisNetworkStackRegistry.ProbeAsync(target, 3000, cancel.Token);
                if (result != null && result.Reachable && BasisNetworkManagement.Ip == ip && BasisNetworkManagement.Port == port)
                {
                    _serverName = result.Name ?? string.Empty;
                    _serverMotd = result.Motd ?? string.Empty;
                    Changes.Refresh();
                }
            }
            catch (Exception exception)
            {
                BasisDebug.LogWarning($"The server's name could not be read: {exception.Message}");
            }
            finally
            {
                _asking = false;
            }
        }

        // ---- The changes, and what ends them ----

        private static AdminPendingChanges _changes;

        public static AdminPendingChanges Changes
        {
            get
            {
                if (_changes == null)
                {
                    _changes = new AdminPendingChanges(Send, () => Time.realtimeSinceStartup);
                    _changes.NotTaken += OnNotTaken;
                    BasisNetworkModeration.OnServerStateReceived -= OnServerState;
                    BasisNetworkModeration.OnServerStateReceived += OnServerState;
                    BasisNetworkModeration.OnServerMessage -= OnServerMessage;
                    BasisNetworkModeration.OnServerMessage += OnServerMessage;
                    BasisNetworkModeration.OnServerStateLost -= OnConnectionLost;
                    BasisNetworkModeration.OnServerStateLost += OnConnectionLost;
                    BasisMainMenu.OpenStateChanged -= OnMenuOpenChanged;
                    BasisMainMenu.OpenStateChanged += OnMenuOpenChanged;
                }
                return _changes;
            }
        }

        private static AdminPage _page;

        private static bool PageShown => _page != null && _page.IsShown;

        /// <summary>What the server did not take the last time, for the bar on the page.</summary>
        public static string NotTakenNames { get; private set; } = string.Empty;

        /// <summary>Whether the page is to come back as it was left.</summary>
        public static bool ReturnToPlace;

        public static void Save()
        {
            NotTakenNames = string.Empty;
            Changes.Save();
            Watch();
        }

        public static void Undo()
        {
            NotTakenNames = string.Empty;
            Changes.Undo();
        }

        public static void PageOpened(AdminPage page)
        {
            _page = page;
            BasisNetworkManagement.OnlocalPermissionsChanged -= OnPermissionsChanged;
            BasisNetworkManagement.OnlocalPermissionsChanged += OnPermissionsChanged;
        }

        public static void PageLeft(AdminPage page)
        {
            NotTakenNames = string.Empty;
            if (Changes.WaitingCount > 0)
            {
                if (!_watch.Active)
                {
                    page.RememberPlace();
                }
                _watch.PageLeft();
                Watch();
            }
        }

        private static void OnServerState() => Changes.Refresh();

        private static void OnServerMessage(string text)
        {
            if (text != null && text.StartsWith(BasisNetworkModeration.RefusalPrefix, StringComparison.Ordinal))
            {
                Changes.Refuse(text.Substring(BasisNetworkModeration.RefusalPrefix.Length).Trim());
            }
        }

        private static void OnNotTaken(List<AdminPendingChanges.Change> changes)
        {
            if (PageShown)
            {
                NotTakenNames = Names(changes);
                return;
            }
            Changes.Drop(changes.Contains);
            Notice(K + "notTaken", changes);
        }

        private static void OnConnectionLost()
        {
            _serverName = _serverMotd = null;
            _protection.Clear();
            Lose(_ => true, K + "lost.connection");
        }

        private static void OnPermissionsChanged()
        {
            bool admin = BasisNetworkModeration.LocalPlayerHasNode(PermNodes.PermissionsView);
            Lose(change => !admin || !BasisNetworkModeration.LocalPlayerHasNode(change.Field.Node),
                K + (BasisNetworkConnection.LocalPlayerPeer == null ? "lost.connection" : "lost.permission"));
        }

        private static void Lose(Predicate<AdminPendingChanges.Change> match, string textKey)
        {
            List<AdminPendingChanges.Change> lost = Changes.Drop(match);
            if (lost.Count > 0)
            {
                CloseQuestion();
                Notice(textKey, lost);
            }
        }

        private static string Names(List<AdminPendingChanges.Change> changes)
        {
            List<string> names = new();
            for (int index = 0; index < changes.Count && index < AdminPendingChanges.MostRows; index++)
            {
                names.Add(changes[index].Field.Title());
            }
            string text = string.Join(", ", names);
            int more = changes.Count - names.Count;
            return more > 0 ? text + " " + BasisLocalization.Get(K + "leave.more", more) : text;
        }

        // ---- Telling and asking ----

        private static AdminLeaveWatch _watch;
        private static bool _ticking, _goBack;
        private static string _notice;
        private static BasisMenuDialoguePanel _question;

        private static void Notice(string textKey, List<AdminPendingChanges.Change> changes)
        {
            _notice = BasisLocalization.Get(textKey, Names(changes));
            Watch();
        }

        private static void Watch()
        {
            if (!_ticking)
            {
                _ticking = true;
                BasisFrameClock.AddRequest();
                BasisFrameClock.OnTick += Tick;
            }
        }

        private static void OnMenuOpenChanged(bool open)
        {
            if (open && _watch.Active)
            {
                _watch.MenuOpened();
                Watch();
            }
        }

        private static void Tick()
        {
            if (_askInfoAt > 0f && Time.realtimeSinceStartup >= _askInfoAt)
            {
                _askInfoAt = 0f;
                _ = ReadServerInfo();
            }
            Changes.CheckAnswers();

            BasisMenuBase<BasisMainMenu> menu = BasisMainMenu.Instance;
            bool open = menu != null && menu.MenuObjectInstance;
            bool busy = open && (BasisMainMenu.IsTemporarilyHidden || (menu.Dialogue && !menu.Dialogue.IsReleased));
            if (_goBack && !busy)
            {
                _goBack = false;
                ReturnToPlace = true;
                SettingsProvider.ShowTab(SettingsProvider.AdminTabKey);
                if (ReturnToPlace && PageShown)
                {
                    _page.ReturnToPlace();
                }
                return;
            }
            if (_notice != null && !busy)
            {
                string text = _notice;
                _notice = null;
                ShowNotice(text, open);
                return;
            }
            if (_watch.Active && _watch.Tick(Changes.WaitingCount > 0, PageShown, open, busy))
            {
                Ask();
                return;
            }
            if (!Changes.AnySent && _askInfoAt <= 0f && _notice == null && !_goBack && !(_watch.Active && open))
            {
                _ticking = false;
                BasisFrameClock.OnTick -= Tick;
                BasisFrameClock.RemoveRequest();
            }
        }

        private static void ShowNotice(string text, bool menuOpen)
        {
            string title = BasisLocalization.Get("settings.tab.admin");
            if (menuOpen)
            {
                BasisMainMenu.Instance.OpenDialogue(title, text, BasisLocalization.Get("ui.ok"), _ => { });
                return;
            }
            // Nobody asked for the menu, so it waits in the list of notifications.
            BasisNotificationCenter.AddPending(title, text, AddressableAssets.Sprites.Information, () =>
            {
                _notice = text;
                Watch();
            });
        }

        private static void CloseQuestion()
        {
            BasisMenuDialoguePanel question = _question;
            _question = null;
            _watch.Answered();
            if (question != null && !question.IsReleased)
            {
                question.ReleaseInstance();
            }
        }

        private static void Ask()
        {
            List<AdminPendingChanges.Change> waiting = Changes.Waiting();
            string title = waiting.Count == 1 ? BasisLocalization.Get(K + "leave.titleOne", waiting[0].Field.Title()) : BasisLocalization.Get(K + "leave.title");
            BasisMenuBase<BasisMainMenu> menu = BasisMainMenu.Instance;
            BasisMenuDialoguePanel before = menu.Dialogue;
            menu.OpenDialogue(title, BasisLocalization.Get(K + "leave.body"), BasisLocalization.Get("ui.save"), BasisLocalization.Get(K + "leave.keep"), save =>
            {
                _question = null;
                _watch.Answered();
                if (save)
                {
                    Save();
                }
                else
                {
                    _goBack = true;
                    Watch();
                }
            });
            BasisMenuDialoguePanel question = menu.Dialogue;
            if (question == null || question == before)
            {
                return;
            }
            _question = question;
            question.CaptureOnClose = false;
            question.EnableAlternate(BasisLocalization.Get(K + "leave.drop"), () =>
            {
                _question = null;
                _watch.Answered();
                Undo();
            });
            question.OnInstanceReleased += () =>
            {
                if (_question == question)
                {
                    _question = null;
                    _watch.Dismissed();
                }
            };

            List<BasisMenuDialoguePanel.DetailRow> rows = new();
            List<(string Name, string Text)> lines = AdminPendingChanges.Describe(waiting,
                (from, to) => BasisLocalization.Get(K + "leave.fromTo", from, to),
                now => BasisLocalization.Get(K + "changedMeanwhile", now), out int more);
            foreach ((string name, string text) in lines)
            {
                rows.Add(new BasisMenuDialoguePanel.DetailRow(name, text, true, true));
            }
            if (more > 0)
            {
                rows.Add(new BasisMenuDialoguePanel.DetailRow(BasisLocalization.Get(K + "leave.more", more), string.Empty));
            }
            question.ShowDetails(rows);
        }
    }
}
