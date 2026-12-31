using Unity.Scripting.LifecycleManagement;
using Basis.BasisUI;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Common;
using Basis.Scripts.Device_Management.Devices.Desktop;
using Basis.Scripts.Drivers;
using Basis.Network.Core;
using System;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace Basis.Scripts.Networking
{
    /// <summary>
    /// Framework-side connection orchestration, independent of any menu UI. Owns the
    /// disconnect/reconnect/bundle-load/connect sequence, the loading-bar progress
    /// reporting, and the <c>--connection=</c> command-line bootstrap so a headless or
    /// custom-UI application can connect without the Servers panel package present.
    /// The Servers panel (com.basis.provider.servers) is a thin UI on top of this.
    /// </summary>
    [AutoStaticsCleanup]
    public static partial class BasisConnectionService
    {
        public const string UsernameFileName = "CachedUserName.BAS";
        public const string LastConnectedServerIdFile = "LastConnectedServerId.BAS";

        public static bool AutoConnectAttempted;
        public static bool HasBootstrapConnection { get; private set; }
        private static bool _connectInProgress;
        public static bool ConnectInProgress => _connectInProgress || ClientConnecting;

        public static bool ClientConnecting =>
            !BasisNetworkConnection.LocalPlayerIsConnected
            && (BasisNetworkConnection.LocalPlayerPeer != null || BasisNetworkConnectionWatchdog.Health == BasisConnectionHealth.Connecting);

        // Stable key the loading bar uses to merge updates for the same connection
        // attempt, distinct from the bundle-load key BasisSceneLoad reports under.
        private const string ConnectionProgressKey = "BasisServerConnection";

        private static ServerDirectoryEntry _lastTarget;
        private static string _lastUserName;

        /// <summary>
        /// True when a previous <see cref="ConnectAsync"/> left enough state behind to re-issue the
        /// same connection. Host mode is excluded on purpose: the "server" there is this process's
        /// own runner, so restarting it in a retry loop recovers nothing the user cannot do faster
        /// by re-hosting.
        /// </summary>
        public static bool HasReconnectTarget => _lastTarget != null && !string.IsNullOrWhiteSpace(_lastUserName);
        public static event Action<ServerDirectoryEntry> PasswordRequired;
        public static bool TryRequestPassword()
        {
            ServerDirectoryEntry entry = _lastTarget;
            Action<ServerDirectoryEntry> handler = PasswordRequired;
            if (entry == null || handler == null) return false;
            CompleteConnectionProgress();
            try
            {
                handler(entry);
                return true;
            }
            catch (Exception ex)
            {
                BasisDebug.LogError($"PasswordRequired handler threw: {ex.Message}", BasisDebug.LogTag.Networking);
                return false;
            }
        }

        /// <summary>
        /// Re-issues the last connection, used by <see cref="BasisNetworkConnectionWatchdog"/>.
        /// </summary>
        public static Task ReconnectAsync(ushort protocolVersion = 0)
        {
            if (!HasReconnectTarget)
            {
                return Task.CompletedTask;
            }
            return ConnectAsync(_lastTarget, _lastUserName, false, protocolVersion);
        }

        public static void ReportConnectionProgress(float progress, string message) =>
            BasisSceneLoad.progressCallback.ReportProgress(ConnectionProgressKey, progress, message ?? string.Empty);

        public static void ReportConnectionError(string message)
        {
            CompleteConnectionProgress();

            string body = message ?? string.Empty;
            bool menuWasAlreadyOpen = BasisMainMenu.Instance != null;

            if (!menuWasAlreadyOpen)
            {
                BasisMainMenu.Open();
            }
            else if (BasisMainMenu.Instance.Dialogue)
            {
                BasisMainMenu.Instance.Dialogue.ReleaseInstance();
            }

            if (BasisMainMenu.Instance != null)
            {
                BasisMainMenu.Instance.OpenDialogue(
                    BasisLocalization.Get("menu.servers.error.title"),
                    body,
                    BasisLocalization.Get("ui.ok"),
                    _ => { },
                    category: BasisNotificationCategory.Network);
            }
            else
            {
                BasisDebug.LogError(body);
            }
        }

        public static void CompleteConnectionProgress() =>
            BasisSceneLoad.progressCallback.ReportProgress(ConnectionProgressKey, 100f, string.Empty);

        /// <summary>
        /// Panel-independent connection routine. Reports progress through the loading bar,
        /// disconnects any existing session, sets the network manager fields, loads the
        /// asset bundle, and triggers the connection. Host-mode configuration (server name,
        /// MOTD, locks, …) is applied by the caller onto <see cref="BasisNetworkManagement"/>
        /// before invoking this; both the Servers panel Connect button and the
        /// <c>--connection=</c> CLI bootstrap call this directly.
        /// </summary>
        public static async Task ConnectAsync(ServerDirectoryEntry entry, string userName, bool isHostMode = false, ushort protocolVersion = 0)
        {
            if (ConnectInProgress)
            {
                BasisDebug.LogWarning("Connect requested while a connection attempt is already in progress; ignoring.");
                return;
            }
            _connectInProgress = true;
            try
            {
                BasisNetworkConnectionWatchdog.NotifyConnectStarting();
                ReportConnectionProgress(5f, BasisLocalization.Get("menu.servers.status.initializing"));

                if (BasisNetworkConnection.LocalPlayerIsConnected)
                {
                    ReportConnectionProgress(15f, BasisLocalization.Get("menu.servers.status.disconnecting"));
                    Action afterLeaving = await BasisLoadingWorld.BeforeServerSwitch(!isHostMode && IsSameServer(_lastTarget, entry));
                    try
                    {
                        await TeardownAsync();
                    }
                    finally
                    {
                        afterLeaving?.Invoke();
                    }
                }

                if (!BasisNetworkManagement.IsInitialized)
                {
                    ReportConnectionError(BasisLocalization.Get("menu.servers.error.noNetworkLayer"));
                    BasisDebug.LogError("Missing Networking layer!");
                    return;
                }

                ReportConnectionProgress(40f, BasisLocalization.Get("menu.servers.status.preparing"));
                BasisLocalPlayer.Instance.DisplayName = userName.Trim();
                BasisLocalPlayer.Instance.SetSafeDisplayname();
                BasisDataStore.SaveString(BasisLocalPlayer.Instance.DisplayName, UsernameFileName);
                if (entry.CanAutoConnect) BasisDataStore.SaveString(entry.Id, LastConnectedServerIdFile);

                string address = entry.Target?.Get(ConnectionTarget.Keys.Address) ?? string.Empty;
                string portString = entry.Target?.Get(ConnectionTarget.Keys.Port) ?? string.Empty;
                ushort port;
                if (!ushort.TryParse(portString, out port)) port = HostPortConnectionTargetParser.DefaultPort;
                BasisServerProtocolMemory.BeginJoin(isHostMode ? null : address, port, ref protocolVersion);
                string stackId = entry.Target?.StackId ?? BasisNetworkStackRegistry.DefaultId;

                BasisNetworkManagement.Port = port;
                BasisNetworkManagement.Ip = address;
                BasisNetworkManagement.Password = entry.HasPassword ? entry.Password : string.Empty;
                BasisNetworkManagement.IsHostMode = isHostMode;
                BasisNetworkManagement.NetworkStackId = stackId;
                BasisNetworkManagement.ProtocolVersion = protocolVersion;

                ReportConnectionProgress(60f, BasisLocalization.Get("menu.servers.status.loadingBundle"));

                // Probe the server while the bundle loads to discover which address family
                // is actually reachable. Skipped in host-mode: the local server may not be
                // listening yet. Non-fatal: if the probe fails we fall back to the hostname.
                bool skipResolve = isHostMode
                    || Application.platform == RuntimePlatform.WebGLPlayer
                    || !string.Equals(stackId, BasisNetworkStackRegistry.LiteNetLibId, StringComparison.OrdinalIgnoreCase);
                Task<ServerProbeResult> resolveTask = skipResolve
                    ? Task.FromResult<ServerProbeResult>(null)
                    : ResolveConnectionAddressAsync(entry.Target);
                await LoadDefaultAssetBundleAsync();
                ServerProbeResult probe = await resolveTask;
                if (probe != null && probe.ResolvedPort != 0 && !string.IsNullOrEmpty(probe.ResolvedHost))
                {
                    BasisDebug.Log($"SRV {address} → {probe.ResolvedHost}:{probe.ResolvedPort}", BasisDebug.LogTag.Networking);
                    BasisNetworkManagement.Ip = probe.ResolvedHost;
                    BasisNetworkManagement.Port = probe.ResolvedPort;
                }
                string resolvedIp = probe?.ResolvedAddress?.ToString();
                if (!string.IsNullOrEmpty(resolvedIp) && resolvedIp != BasisNetworkManagement.Ip)
                {
                    BasisDebug.Log($"Resolved {BasisNetworkManagement.Ip} → {resolvedIp}", BasisDebug.LogTag.Networking);
                    BasisNetworkManagement.Ip = resolvedIp;
                }

                _lastTarget = isHostMode ? null : entry;
                _lastUserName = isHostMode ? null : BasisLocalPlayer.Instance.DisplayName;
                BasisCurrentServer.Record(entry, isHostMode, probe);

                ReportConnectionProgress(90f, BasisLocalization.Get("menu.servers.status.connecting"));
                BasisNetworkManagement.Connect();
                if (BasisDesktopEye.Instance != null)
                {
                    BasisDesktopEye.Instance.LockEye();
                }
                // The loading bar stays up: the handshake is still in flight on the client task, and
                // the watchdog closes the bar once the server answers (or times the attempt out).
                BasisNetworkConnectionWatchdog.NotifyHandshakeStarted();
            }
            catch (TimeoutException tex)
            {
                BasisNetworkConnectionWatchdog.NotifyConnectAborted();
                ReportConnectionError(BasisLocalization.Get("menu.servers.error.timeout"));
                BasisDebug.LogError(tex.ToString());
            }
            catch (Exception ex)
            {
                BasisNetworkConnectionWatchdog.NotifyConnectAborted();
                ReportConnectionError(BasisLocalization.Get("menu.servers.error.connectFailed"));
                BasisDebug.LogError(ex.ToString());
            }
            finally
            {
                _connectInProgress = false;
            }
        }

        public static async Task DisconnectAsync()
        {
            if (_connectInProgress || !BasisNetworkConnection.LocalPlayerIsConnected) return;
            _connectInProgress = true;
            try
            {
                await TeardownAsync();
            }
            finally
            {
                _connectInProgress = false;
            }
        }

        private static bool IsSameServer(ServerDirectoryEntry a, ServerDirectoryEntry b)
        {
            if (a?.Target == null || b?.Target == null) return false;
            return string.Equals(a.Target.StackId, b.Target.StackId, StringComparison.OrdinalIgnoreCase)
                && string.Equals(a.Target.Get(ConnectionTarget.Keys.Address), b.Target.Get(ConnectionTarget.Keys.Address), StringComparison.OrdinalIgnoreCase)
                && a.Target.Get(ConnectionTarget.Keys.Port) == b.Target.Get(ConnectionTarget.Keys.Port);
        }

        private static async Task TeardownAsync()
        {
            BasisDebug.Log("Disconnecting from current connection", BasisDebug.LogTag.Networking);
            using CancellationTokenSource cts = new CancellationTokenSource();
            Task rebootWait = BasisNetworkConnection.WaitForRebootCompleteAsync(cts.Token);
            await BasisNetworkLifeCycle.Destroy();
            await rebootWait;
            BasisNetworkLifeCycle.Initialize();
        }

        private static async Task<ServerProbeResult> ResolveConnectionAddressAsync(ConnectionTarget target)
        {
            try
            {
                using CancellationTokenSource cts = new CancellationTokenSource(3500);
                return await BasisNetworkStackRegistry.ProbeAsync(target, 3000, cts.Token).ConfigureAwait(false);
            }
            catch { }
            return null;
        }

        public static async Task LoadDefaultAssetBundleAsync()
        {
            if (BundledContentHolder.Instance.UseSceneProvidedHere)
            {
                BasisDebug.Log("using Local Asset Bundle or Addressable", BasisDebug.LogTag.Networking);
                if (BundledContentHolder.Instance.UseAddressablesToLoadScene)
                {
                    await BasisSceneLoad.LoadSceneAddressables(
                        BundledContentHolder.Instance.DefaultScene
                            .BasisRemoteBundleEncrypted.RemoteBeeFileLocation);
                }
                else
                {
                    await BasisSceneLoad.LoadSceneAssetBundle(BundledContentHolder.Instance.DefaultScene);
                }
            }
        }

        // ── --connection=address:port#password CLI bootstrap ──────────────────
        // Format of the value (everything after `=`):
        //   address           → port defaults to 4296, no password
        //   address:port      → custom port, no password
        //   address#password  → default port, custom password
        //   address:port#password
        // Both `:` and `#` are required *literally*; the parser tolerates them in
        // either order only as written above. Hostnames and IPv4 work; IPv6 needs
        // `[::1]:4296` brackets (port-detection uses LastIndexOf(':')).

        private const string ConnectionArgPrefix = "--connection=";
        private const string CommandLineEntryId = "__cmdline__";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void RegisterCommandLineAutoConnect()
        {
            if (!TryGetBootstrapConnection(out ServerDirectoryEntry target, out bool isHostMode)) return;
            HasBootstrapConnection = true;

            void Trigger()
            {
                if (AutoConnectAttempted) return;
                AutoConnectAttempted = true;

                if (BasisNetworkConnection.LocalPlayerIsConnected) return;

                string userName = BasisDataStore.LoadString(UsernameFileName, string.Empty);
                if (string.IsNullOrWhiteSpace(userName) && TryGetPageParameter(PageNameParameter, out string pageName)) userName = pageName;
                if (string.IsNullOrWhiteSpace(userName))
                {
                    ReportConnectionError(BasisLocalization.Get("menu.servers.deepLink.usernameRequired.body"));
                    return;
                }

                _ = ConnectAsync(target, userName, isHostMode);
            }

            if (BasisNetworkManagement.IsInitialized) Trigger();
            else BasisNetworkManagement.OnIstanceCreated += Trigger;
        }

        private static bool TryGetBootstrapConnection(out ServerDirectoryEntry entry, out bool isHostMode)
        {
            bool hostReconnect = BasisAppRelaunch.ConsumeHostReconnectRequested();
            isHostMode = false;

            if (TryGetPageConnection(out entry)) return true;
            if (TryGetCommandLineConnection(out entry))
            {
                isHostMode = hostReconnect;
                return true;
            }
            if (BasisDeepLinkProvider.TryConsumeStartupLink(out entry)) return true;
#if UNITY_EDITOR
            if (BasisAppRelaunch.TryConsumeEditorConnection(out string editorConnection)
                && BuildEntryFromConnectionString(editorConnection, out entry))
            {
                isHostMode = hostReconnect;
                return true;
            }
#endif
            entry = null;
            return false;
        }

        private static bool TryGetCommandLineConnection(out ServerDirectoryEntry entry)
        {
            entry = null;
            string[] args;
            try { args = Environment.GetCommandLineArgs(); }
            catch { return false; }
            if (args == null) return false;

            foreach (string arg in args)
            {
                if (string.IsNullOrEmpty(arg)) continue;
                if (!arg.StartsWith(ConnectionArgPrefix, StringComparison.OrdinalIgnoreCase)) continue;

                string value = arg.Substring(ConnectionArgPrefix.Length);
                if (!BuildEntryFromConnectionString(value, out entry))
                {
                    BasisDebug.LogWarning($"--connection arg could not be parsed: {BasisDeepLinkProvider.WithoutSecret(arg)}");
                    return false;
                }
                return true;
            }
            return false;
        }

        public static bool TryBuildEntry(string connectionString, string id, out ServerDirectoryEntry entry)
        {
            if (!BuildEntryFromConnectionString(connectionString, out entry)) return false;
            entry.Id = id;
            entry.CanAutoConnect = false;
            return true;
        }

        private static bool BuildEntryFromConnectionString(string value, out ServerDirectoryEntry entry)
        {
            entry = null;
            if (string.IsNullOrWhiteSpace(value)) return false;
            ConnectionTarget target = BasisNetworkStackRegistry.ParseAddress(value);
            if (string.IsNullOrWhiteSpace(target.Get(ConnectionTarget.Keys.Address))) return false;
            int hash = value.IndexOf('#');
            target.Raw = hash >= 0 ? value.Substring(0, hash) : value;
            string password = target.Get(ConnectionTarget.Keys.Password, string.Empty);

            entry = new ServerDirectoryEntry
            {
                Id = CommandLineEntryId,
                SourceId = SavedServersDirectorySource.Id,
                DisplayName = string.Empty,
                Target = target,
                HasPassword = !string.IsNullOrEmpty(password),
                Password = password,
                CanEdit = false,
                CanRemove = false,
            };
            return true;
        }

        private const string PageConnectionParameter = "connection";
        private const string PagePasswordParameter = "password";
        private const string PageNameParameter = "name";
        private const string PagePortParameter = "port";

        private static bool TryGetPageConnection(out ServerDirectoryEntry entry)
        {
            entry = null;
            if (!TryGetPageParameter(PageConnectionParameter, out string value)) return false;
            if (TryGetPageParameter(PagePortParameter, out string pagePort) && ushort.TryParse(pagePort.Trim(), out ushort port) && port > 0) value = WithPagePort(value, port);
            if (value.IndexOf('#') < 0 && TryGetPageParameter(PagePasswordParameter, out string pagePassword)) value += "#" + pagePassword;
            if (BuildEntryFromConnectionString(value, out entry)) return true;
            BasisDebug.LogWarning($"connection page parameter could not be parsed: {value}");
            return false;
        }

        private static string WithPagePort(string value, ushort port)
        {
            int hash = value.IndexOf('#');
            string left = hash >= 0 ? value.Substring(0, hash) : value;
            string tail = hash >= 0 ? value.Substring(hash) : string.Empty;
            if (left.IndexOf("://", StringComparison.Ordinal) > 0) return HostPortConnectionTargetParser.TryAddUrlPort(left, port, out string url) ? url + tail : value;
            if (!HostPortConnectionTargetParser.TryParseConnectionString(left, out string host, out _, out bool portProvided, out _) || portProvided) return value;
            return (host.IndexOf(':') >= 0 ? $"[{host}]:{port}" : $"{host}:{port}") + tail;
        }

        private static bool TryGetPageParameter(string name, out string value)
        {
            value = null;
            if (Application.platform != RuntimePlatform.WebGLPlayer) return false;
            string url = Application.absoluteURL;
            int start = string.IsNullOrEmpty(url) ? -1 : url.IndexOf('?');
            if (start < 0) return false;
            int end = url.IndexOf('#', start);
            string query = end < 0 ? url.Substring(start + 1) : url.Substring(start + 1, end - start - 1);
            foreach (string pair in query.Split('&'))
            {
                int equals = pair.IndexOf('=');
                if (equals <= 0 || !string.Equals(pair.Substring(0, equals), name, StringComparison.OrdinalIgnoreCase)) continue;
                string raw = pair.Substring(equals + 1).Replace('+', ' ');
                try { value = Uri.UnescapeDataString(raw); }
                catch (UriFormatException) { value = raw; }
                return !string.IsNullOrWhiteSpace(value);
            }
            return false;
        }
    }
}
