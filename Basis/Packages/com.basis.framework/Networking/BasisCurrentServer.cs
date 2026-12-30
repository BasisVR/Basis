using Unity.Scripting.LifecycleManagement;
using Basis.Network.Core;
using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace Basis.Scripts.Networking
{
    [AutoStaticsCleanup]
    public static partial class BasisCurrentServer
    {
        private const int ProbeTimeoutMs = 3000;
        private const float RefreshCooldownSeconds = 5f;

        private static ConnectionTarget _target;
        private static string _address = string.Empty;
        private static string _ip = string.Empty;
        private static ushort _port;
        private static bool _isHost;
        private static ServerProbeResult _info;
        private static float _lastRefresh = float.NegativeInfinity;
        [NoAutoStaticsCleanup]
        private static CancellationTokenSource _refreshCts;

        public static event Action Changed;

        internal static void Record(ServerDirectoryEntry entry, bool isHost, ServerProbeResult probe)
        {
            _refreshCts?.Cancel();
            _target = entry?.Target;
            string address = entry?.Target?.Get(ConnectionTarget.Keys.Address) ?? string.Empty;
            string port = entry?.Target?.Get(ConnectionTarget.Keys.Port) ?? string.Empty;
            _address = string.IsNullOrEmpty(address) ? string.Empty : Format(address, port);
            _ip = BasisNetworkManagement.Ip ?? string.Empty;
            _port = BasisNetworkManagement.Port;
            _isHost = isHost;
            _info = probe != null && probe.Reachable ? probe : null;
            _lastRefresh = _info != null ? Time.unscaledTime : float.NegativeInfinity;
            RaiseChanged();
        }

        private static bool RecordMatches =>
            string.Equals(_ip, BasisNetworkManagement.Ip, StringComparison.Ordinal) && _port == BasisNetworkManagement.Port;

        public static bool IsHost => RecordMatches ? _isHost : BasisNetworkManagement.IsHostMode;

        public static string Address
        {
            get
            {
                if (RecordMatches && !string.IsNullOrEmpty(_address))
                {
                    return _address;
                }
                return Format(BasisNetworkManagement.Ip, BasisNetworkManagement.Port.ToString(CultureInfo.InvariantCulture));
            }
        }

        public static ServerProbeResult Info => RecordMatches ? _info : null;

        public static string Name
        {
            get
            {
                ServerProbeResult info = Info;
                if (info != null)
                {
                    return info.Name ?? string.Empty;
                }
                return IsHost ? BasisNetworkManagement.HostServerName ?? string.Empty : string.Empty;
            }
        }

        public static string Motd
        {
            get
            {
                ServerProbeResult info = Info;
                if (info != null)
                {
                    return info.Motd ?? string.Empty;
                }
                return IsHost ? BasisNetworkManagement.HostServerMotd ?? string.Empty : string.Empty;
            }
        }

        public static void RequestRefresh()
        {
            // Its name and message are all a query adds to what the connection knows, and once is enough for those.
            if (Info != null || !BasisNetworkConnection.LocalPlayerIsConnected || Application.platform == RuntimePlatform.WebGLPlayer)
            {
                return;
            }
            string stackId = string.IsNullOrEmpty(BasisNetworkManagement.NetworkStackId) ? BasisNetworkStackRegistry.DefaultId : BasisNetworkManagement.NetworkStackId;
            if (!string.Equals(stackId, BasisNetworkStackRegistry.LiteNetLibId, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            if (Time.unscaledTime - _lastRefresh < RefreshCooldownSeconds)
            {
                return;
            }
            _lastRefresh = Time.unscaledTime;
            _ = RefreshAsync();
        }

        private static async Task RefreshAsync()
        {
            _refreshCts?.Cancel();
            CancellationTokenSource cts = new CancellationTokenSource(ProbeTimeoutMs + 500);
            _refreshCts = cts;
            string ip = BasisNetworkManagement.Ip;
            ushort port = BasisNetworkManagement.Port;
            ConnectionTarget target = RecordMatches && _target != null ? _target : null;
            if (target == null)
            {
                string portText = port.ToString(CultureInfo.InvariantCulture);
                target = new ConnectionTarget(BasisNetworkStackRegistry.LiteNetLibId, $"{ip}:{portText}");
                target.Set(ConnectionTarget.Keys.Address, ip);
                target.Set(ConnectionTarget.Keys.Port, portText);
            }
            ServerProbeResult result;
            try
            {
                result = await BasisNetworkStackRegistry.ProbeAsync(target, ProbeTimeoutMs, cts.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                BasisDebug.LogWarning($"Server info refresh failed: {ex.Message}", BasisDebug.LogTag.Networking);
                return;
            }
            if (cts.IsCancellationRequested || result == null || !result.Reachable)
            {
                return;
            }
            if (!string.Equals(ip, BasisNetworkManagement.Ip, StringComparison.Ordinal) || port != BasisNetworkManagement.Port)
            {
                return;
            }
            if (!RecordMatches)
            {
                _target = null;
                _address = string.Empty;
                _ip = ip;
                _port = port;
                _isHost = BasisNetworkManagement.IsHostMode;
            }
            _info = result;
            RaiseChanged();
        }

        private static string Format(string address, string port)
        {
            if (string.IsNullOrEmpty(port))
            {
                return address ?? string.Empty;
            }
            bool bareIpv6 = address != null && address.IndexOf(':') >= 0 && !address.StartsWith("[", StringComparison.Ordinal);
            return bareIpv6 ? $"[{address}]:{port}" : $"{address}:{port}";
        }

        private static void RaiseChanged()
        {
            try
            {
                Changed?.Invoke();
            }
            catch (Exception ex)
            {
                BasisDebug.LogError($"BasisCurrentServer.Changed handler threw: {ex.Message}", BasisDebug.LogTag.Networking);
            }
        }
    }
}
