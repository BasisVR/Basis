using Unity.Scripting.LifecycleManagement;
using Basis.BasisUI;
using Basis.Network.Core;
using Basis.Scripts.Avatar;
using Basis.Scripts.BasisCharacterController;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Drivers;
using Basis.Scripts.Networking.NetworkedAvatar;
using Basis.Scripts.Networking.Transmitters;
using Basis.Scripts.UI.UI_Panels;
using BasisNetworkClient;
using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using static SerializableBasis;

namespace Basis.Scripts.Networking
{
    /// <summary>
    /// Connection/session management, server runner, time utilities, and send helpers.
    /// </summary>
    [AutoStaticsCleanup]
    public static partial class BasisNetworkConnection
    {
        public static NetPeer LocalPlayerPeer { get; set; }
        public static NetworkClient NetworkClient { get; set; } = new NetworkClient();
        public static bool LocalPlayerIsConnected { get; set; }
        public static BasisNetworkServerRunner BasisNetworkServerRunner = null;
#if UNITY_SERVER
        public static bool HeadlessReconnectSuppressed { get; set; }
        public static Action<DisconnectInfo> OnDisconnectedAfterReboot;
#endif
        private static void LogErrorOutput(string msg) => BasisDebug.LogError(msg, BasisDebug.LogTag.Networking);
        private static void LogWarningOutput(string msg) => BasisDebug.LogWarning(msg);
        private static void LogOutput(string msg) => BasisDebug.Log(msg, BasisDebug.LogTag.Networking);
        public static bool TryGetLocalPlayerID(out ushort localId)
        {
            localId = 0;
            if (LocalPlayerPeer == null) return false;
            localId = (ushort)LocalPlayerPeer.RemoteId;
            return true;
        }
        public static void Connect(ushort port, string ipString, string primitivePassword, bool isHostMode, string networkStackId = "", bool legacyLogin = false, ushort protocolVersion = 0)
        {
            BNL.LogOutput -= LogOutput;
            BNL.LogOutput += LogOutput;
            BNL.LogWarningOutput -= LogWarningOutput;
            BNL.LogWarningOutput += LogWarningOutput;
            BNL.LogErrorOutput -= LogErrorOutput;
            BNL.LogErrorOutput += LogErrorOutput;

            string stackIdentityProvider = legacyLogin ? null : BasisNetworkStackRegistry.IdentityProviderFor(BasisNetworkStackRegistry.ParseStackList(networkStackId)[0]);
            PlayerIdentity identity = (string.IsNullOrEmpty(stackIdentityProvider) ? null : BasisPlayerIdentityRegistry.Resolve(stackIdentityProvider)) ?? BasisPlayerIdentityRegistry.ResolveActive();
            string uuid = identity?.Uuid ?? string.Empty;
            string companyName = Application.companyName, productName = Application.productName;

            bool runsInBrowser = Application.platform == RuntimePlatform.WebGLPlayer;
            if (isHostMode && runsInBrowser)
            {
                BasisDebug.LogError("A web build cannot host a server; connect to one instead.", BasisDebug.LogTag.Networking);
                HandleDisconnection(null, new DisconnectInfo { Reason = DisconnectReason.ConnectionFailed });
                return;
            }

            if (isHostMode)
            {
                ipString = "localhost";
                BasisNetworkServerRunner = new BasisNetworkServerRunner();
                var serverConfig = new Configuration
                {
                    IPv4Address = ipString,
                    SetPort = port,
                    HasFileSupport = false,
                    UseAuthIdentity = true,
                    UseAuth = BasisNetworkManagement.HostUseAuth,
                    Password = primitivePassword,
                    EnableStatistics = BasisSettingsDefaults.EnableStatistics.RawValue,
                    NetworkStackId = networkStackId ?? string.Empty,
                    ServerName = string.IsNullOrWhiteSpace(BasisNetworkManagement.HostServerName) ? "Basis Server" : BasisNetworkManagement.HostServerName,
                    ServerMotd = BasisNetworkManagement.HostServerMotd ?? string.Empty,
                    ServerUUID = string.IsNullOrWhiteSpace(BasisNetworkManagement.HostServerUUID)
                        ? Guid.NewGuid().ToString("N")
                        : BasisNetworkManagement.HostServerUUID,
                    CompanyName = companyName,
                    ProductName = productName,
                    PeerLimit = BasisNetworkManagement.HostPeerLimit <= 0 ? ushort.MaxValue : BasisNetworkManagement.HostPeerLimit,
                    EnableConsole = BasisNetworkManagement.HostEnableConsole,
                    AvatarsLocked = BasisNetworkManagement.HostAvatarsLocked,
                    PropsLocked = BasisNetworkManagement.HostPropsLocked,
                    WorldsLocked = BasisNetworkManagement.HostWorldsLocked,
                    ThirdPersonDisabled = BasisNetworkManagement.HostThirdPersonDisabled,
                };
                BasisNetworkServerRunner.Initialize(serverConfig, string.Empty, uuid);
            }

            BasisDebug.Log($"Connecting with Port {port} IpString {ipString}");
            BasisP2PManager.StampServerEndpoint(ipString, port);

            var basisLocalPlayer = BasisLocalPlayer.Instance;
            basisLocalPlayer.UUID = uuid;

            byte[] avatarBytes = BasisAvatarHostClient.OutboundAvatarBytes(basisLocalPlayer.AvatarMetaData, basisLocalPlayer.AvatarLoadMode);

            // Calibration usually happens before ever connecting, so the body fit has to ride the very
            // first record — otherwise the server stores identity for us and nobody sees the fitted
            // proportions until the next recalibration happens to produce a different answer.
            Basis.IK.BasisBodyFitResult bodyFit = Basis.Scripts.Drivers.BasisLocalRigDriver.AppliedBodyFit;

            var readyMessage = new ReadyMessage
            {
                clientAvatarChangeMessage = new ClientAvatarChangeMessage
                {
                    byteArray = avatarBytes,
                    loadMode = basisLocalPlayer.AvatarLoadMode,
                    LocalAvatarIndex = 0,
                    ArmScale = bodyFit.HasArmFit ? bodyFit.ArmScale : 1f,
                    LegScale = bodyFit.HasBodyFit ? bodyFit.LegScale : 1f,
                    TorsoScale = bodyFit.HasBodyFit ? bodyFit.TorsoScale : 1f,
                },
                playerMetaDataMessage = new ClientMetaDataMessage
                {
                    playerUUID = basisLocalPlayer.UUID,
                    playerDisplayName = basisLocalPlayer.DisplayName,
                    playerPlatform = basisLocalPlayer.PlayerPlatform,
                }
            };

            BasisNetworkAvatarCompressor.InitialAvatarData(basisLocalPlayer.BasisAvatar.Animator, out var dataSet);
            readyMessage.localAvatarSyncMessage = dataSet.LASM;

            BasisDebug.Log("Network Starting Client");

            void StartClient()
            {
                try
                {
                    if (isHostMode)
                    {
                        // The embedded server's own startup (socket bind, auth/config init) runs on
                        // its own background task; without waiting for it here, this client's dial-in
                        // to "localhost" can race ahead of the server actually listening and get
                        // dropped before the connect handshake has anything to answer it.
                        BasisNetworkServerRunner.serverTask.GetAwaiter().GetResult();
                    }
                    var serverConfig = new Configuration
                    {
                        IPv4Address = ipString,
                        HasFileSupport = false,
                        UseAuthIdentity = true,
                        UseAuth = true,
                        Password = primitivePassword,
                        EnableStatistics = BasisSettingsDefaults.EnableStatistics.RawValue,
                        NetworkStackId = BasisNetworkStackRegistry.ParseStackList(networkStackId)[0],
                    };
                    // Pass the token into anything that supports cancellation
                    LocalPlayerPeer = NetworkClient.StartClient(
                        ipString, port, readyMessage,
                        Encoding.UTF8.GetBytes(primitivePassword), companyName, productName, serverConfig, legacyLogin: legacyLogin, protocolVersion: protocolVersion);

                    NetworkClient.listener.PeerConnectedEvent -= PeerConnectedEvent;
                    NetworkClient.listener.PeerConnectedEvent += PeerConnectedEvent;
                    NetworkClient.listener.PeerDisconnectedEvent -= BasisNetworkConnection.HandleDisconnection;
                    NetworkClient.listener.PeerDisconnectedEvent += BasisNetworkConnection.HandleDisconnection;
                    BasisNetworkEvents.EnsureInitialized();
                    NetworkClient.listener.NetworkReceiveEvent -= BasisNetworkEvents.NetworkReceiveEvent;
                    NetworkClient.listener.NetworkReceiveEvent += BasisNetworkEvents.NetworkReceiveEvent;

                    if (LocalPlayerPeer != null)
                    {
                        BasisDebug.Log("Network Client Started " + LocalPlayerPeer.RemoteId);

                    }
                    else
                    {
                        HandleDisconnection(null, new DisconnectInfo
                        {
                            Reason = DisconnectReason.ConnectionFailed
                        });
                    }
                }
                catch (Exception ex)
                {
                    BasisDebug.LogError("Client task error: " + ex, BasisDebug.LogTag.Networking);
                    HandleDisconnection(null, new DisconnectInfo
                    {
                        Reason = DisconnectReason.UnknownHost
                    });
                }
            }

            if (runsInBrowser)
            {
                StartClient();
            }
            else
            {
                _ = Task.Run(StartClient);
            }
        }
        public static void OnDestroy()
        {
            BasisNetworkAvatarCompressor.Dispose();
        }
        private static void PeerConnectedEvent(NetPeer peer)
        {
            BasisDebug.Log("Transport connected; awaiting authentication before local player setup.");
            LocalPlayerPeer = peer;
        }

        public static void SetupLocalPlayer(NetPeer peer)
        {
            BasisDebug.Log("Authentication confirmed! Now setting up Networked Local Player");
#if UNITY_SERVER
            BasisHeadlessRuntimeStatus.MarkConnected();
#endif

            BasisDeviceManagement.EnqueueOnMainThread(() =>
            {
                if (LocalPlayerIsConnected)
                {
                    return;
                }
                BasisDebug.Log("SetupLocalPlayer On MainThread");
                BasisServerProtocolMemory.NoteJoined(NetworkClient.LegacyLogin, NetworkClient.ProtocolVersion);
                try
                {
#if UNITY_SERVER
                    Basis.Scripts.Device_Management.Devices.Headless.BasisHeadlessInput.Instance?.ResumeMovement();
#endif
                    LocalPlayerPeer = peer;
                    ushort localPlayerID = (ushort)peer.RemoteId;

                    var transmitter = new BasisNetworkTransmitter(localPlayerID);
                    BasisNetworkManagement.Transmitter = transmitter;
                    BasisNetworkManagement.LocalAccessTransmitter = transmitter;
                    transmitter.Player = BasisLocalPlayer.Instance;

                    if (BasisLocalPlayer.Instance.LocalAvatarDriver != null)
                    {
                        transmitter.TransmissionResults.BasisNetworkTransmitter = transmitter;
                    }
                    else
                    {
                        BasisDebug.LogError("Missing CharacterIKCalibration");
                    }

                    if (!BasisNetworkPlayers.AddPlayer(transmitter))
                    {
                        BasisDebug.LogError($"Cannot add player {localPlayerID}");
                    }

                    transmitter.Initialize();

                    LocalPlayerIsConnected = true;

                    BasisNetworkPlayer.OnLocalPlayerJoined?.Invoke(transmitter, BasisLocalPlayer.Instance);
                    BasisNetworkPlayer.OnPlayerJoined?.Invoke(transmitter);

                    // The avatar was picked before any of this existed, so nothing has had cause to
                    // check whether the rest of the server can actually fetch it. Has to run after
                    // LocalPlayerIsConnected, which is the flag the check gates on.
                    BasisLocalAvatarNetworkNotice.NotifyIfLocalOnly();
                    NotifyIfLegacyServer();
                }
                catch (Exception ex)
                {
                    BasisDebug.LogError($"Error setting up the local player: {ex.Message} {ex.StackTrace}");
                }
            });
        }
        private static void NotifyIfLegacyServer()
        {
            if (NetworkClient == null)
            {
                return;
            }
            string title, body;
            if (NetworkClient.LegacyLogin)
            {
                BasisDebug.LogWarning($"Joined a server on network protocol v{BasisNetworkVersion.LegacyLoginVersion} using its older login.", BasisDebug.LogTag.Networking);
                title = BasisLocalization.Get("network.legacyServer.title");
                body = BasisLocalization.Get("network.legacyServer.body", BasisNetworkVersion.LegacyLoginVersion);
            }
            else if (BasisNetworkVersion.SendsUnlockPasswords(false, NetworkClient.ProtocolVersion))
            {
                BasisDebug.LogWarning($"Joined a server on network protocol v{NetworkClient.ProtocolVersion} as v{NetworkClient.ProtocolVersion}; unlock passwords go through this server the old way.", BasisDebug.LogTag.Networking);
                title = BasisLocalization.Get("network.passwordServer.title");
                body = BasisLocalization.Get("network.passwordServer.body", NetworkClient.ProtocolVersion, BasisNetworkVersion.ServerVersion);
            }
            else
            {
                return;
            }
            if (!BasisNotificationCenter.RouteToNotifications && !BasisMainMenu.Instance)
            {
                BasisMainMenu.Open();
            }
            BasisMenuDialoguePanel.CreateNew(title, body, BasisLocalization.Get("ui.ok"), (Action<bool>)null, true, BasisPanelSeverity.Caution);
        }
        public static bool TryRetryWithLegacyLogin(ushort serverVersion)
        {
            BasisServerProtocolMemory.NoteServerVersion(serverVersion);
            if (NetworkClient == null || !BasisConnectionService.HasReconnectTarget)
            {
                return false;
            }
            bool legacyLogin;
            ushort protocolVersion;
            if (NetworkClient.ProtocolVersion == BasisNetworkVersion.ServerVersion && !NetworkClient.LegacyLogin)
            {
                if (!BasisNetworkVersion.TryGetFallback(serverVersion, out legacyLogin, out protocolVersion))
                {
                    return false;
                }
            }
            else if (!BasisServerProtocolMemory.TryGetCorrection(serverVersion, NetworkClient.LegacyLogin, NetworkClient.LegacyLogin ? (ushort)0 : NetworkClient.ProtocolVersion, out legacyLogin, out protocolVersion))
            {
                return false;
            }
            if (!legacyLogin && protocolVersion == 0)
            {
                BasisDebug.Log($"Server is on network protocol v{serverVersion} now; reconnecting as v{serverVersion}.", BasisDebug.LogTag.Networking);
            }
            else
            {
                BasisDebug.LogWarning(legacyLogin ? $"Server is out of date (network protocol v{serverVersion}); reconnecting with its older login." : $"Server is on network protocol v{serverVersion}; reconnecting as v{serverVersion}, which shares unlock passwords the old way.", BasisDebug.LogTag.Networking);
            }
            _ = ReconnectWithLegacyLoginAsync(serverVersion, legacyLogin, protocolVersion);
            return true;
        }
        private static async Task ReconnectWithLegacyLoginAsync(ushort serverVersion, bool legacyLogin, ushort protocolVersion)
        {
            using CancellationTokenSource cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            try
            {
                await WaitForRebootCompleteAsync(cts.Token);
            }
            catch (OperationCanceledException)
            {
                BasisConnectionService.ReportConnectionError(BasisLocalization.Get("menu.servers.reject.updateServer.body", serverVersion, BasisNetworkVersion.ServerVersion));
                return;
            }
            await BasisConnectionService.ReconnectAsync(legacyLogin, protocolVersion);
        }
        public static Action OnRebootComplete;
        public static void HandleDisconnection(NetPeer peer, DisconnectInfo disconnectInfo)
        {
            BasisDeviceManagement.EnqueueOnMainThread(async () =>
            {
#if UNITY_SERVER
                if (disconnectInfo.Reason == DisconnectReason.Timeout)
                {
                    string peerId = peer == null ? "null" : peer.RemoteId.ToString();
                    BasisDebug.LogWarning($"Headless timeout diagnostic: peer={peerId}, localConnected={LocalPlayerIsConnected}, playerReady={BasisLocalPlayer.PlayerReady}, realtime={Time.realtimeSinceStartup:F1}s", BasisDebug.LogTag.Networking);
                }
                Basis.Scripts.Device_Management.Devices.Headless.BasisHeadlessInput.Instance?.StopMovement();
#endif
                BasisNetworkConnectionWatchdog.NotifyDisconnected(disconnectInfo);
                BasisNetworkAvatarCompressor.Dispose();
                BasisP2PManager.Shutdown();
                BasisAvatarRateRegistry.Reset();
                BasisLocomotionOverrides.RemoveAll(true);
                // Server-pushed global locks are process-wide statics: drop them with the
                // connection or they stay in force offline and into whatever loads next.
                BasisNetworkModeration.ResetGlobalLockState();
                // The desktop fly toggle writes BaselineMode directly instead of going through
                // the override stack, so RemoveAll above never touches it, and the driver
                // survives the reconnect — without this a player stays flying into the next server.
                if (BasisLocalPlayer.Instance != null)
                {
                    BasisLocalPlayer.Instance.LocalCharacterDriver.BaselineMode = BasisLocalCharacterDriver.Mode.Walk;
                    BasisLocalPlayer.Instance.LocalCharacterDriver.SetMode(BasisLocalCharacterDriver.Mode.Walk);
                }
                await BasisNetworkLifeCycle.RebootManagement(true, peer, disconnectInfo);
                BasisNetworkConnectionWatchdog.NotifyRebootComplete();
#if UNITY_SERVER
                if (!HeadlessReconnectSuppressed)
                {
                    OnDisconnectedAfterReboot?.Invoke(disconnectInfo);
                }
#endif
                OnRebootComplete?.Invoke();
            });
        }
        public static Task WaitForRebootCompleteAsync(CancellationToken ct = default)
        {
            // Run continuations asynchronously to avoid executing awaiting code inside the event invoke call stack.
            var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            void Handler()
            {
                OnRebootComplete -= Handler;
                tcs.TrySetResult(true);
            }

            OnRebootComplete += Handler;

            // Cancellation support
            CancellationTokenRegistration ctr = default;
            if (ct.CanBeCanceled)
            {
                ctr = ct.Register(() =>
                {
                    OnRebootComplete -= Handler;
                    tcs.TrySetCanceled(ct);
                });
            }
            // No timeout; still dispose registration when done
            _ = tcs.Task.ContinueWith(_ => ctr.Dispose(), TaskScheduler.Default);

            return tcs.Task;
        }
    }
}
