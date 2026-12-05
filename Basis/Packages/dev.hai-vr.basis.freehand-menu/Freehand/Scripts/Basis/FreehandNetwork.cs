using System;
using Basis.Network.Core;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Networking;
using Basis.Scripts.Networking.NetworkedAvatar;
using Unity.Scripting.LifecycleManagement;

namespace HVR.Freehand.Internal
{
    // The menu's network channel (replaces BasisNetworkShim and the prop's network behaviour). Like Basis' image pickup, the menu asks the server for a network id for a fixed name
    // each time the local player joins a server, listens to the messages of that id and sends its packets to it. The id belongs to the server that issued it: it is dropped when
    // the local player leaves.
    [AutoStaticsCleanup]
    internal static partial class FreehandNetwork
    {
        private const string Identifier = "HVR.Freehand.Menu";

        private static bool _started;
        private static bool _hasId;
        private static ushort _messageId;
        private static int _generation;     // goes up on every join and leave: an answer from an older connection is ignored
        private static int _resolving = -1;

        /// <summary>The id arrived: sending is possible.</summary>
        internal static event Action Ready;

        /// <summary>A packet of another player: (player id, bytes, delivery method).</summary>
        internal delegate void ReceivedHandler(ushort playerId, byte[] buffer, DeliveryMethod method);   // own delegate type: the generated cleanup code would otherwise write Basis.Network.Core.DeliveryMethod, which HVR.Basis shadows
        internal static event ReceivedHandler Received;

        /// <summary>Another player left (their player id).</summary>
        internal static event Action<ushort> PlayerLeft;

        /// <summary>The local player left the server: the player ids heard so far belonged to it.</summary>
        internal static event Action Left;

        internal static bool CanSend { get { return _hasId; } }

        internal static void Start()
        {
            if (_started) return;
            _started = true;
            BasisNetworkPlayer.OnLocalPlayerJoined += OnLocalPlayerJoined;
            BasisNetworkPlayer.OnLocalPlayerLeft += OnLocalPlayerLeft;
            BasisNetworkPlayer.OnRemotePlayerLeft += OnRemotePlayerLeft;
            if (BasisNetworkConnection.LocalPlayerIsConnected) Resolve();
        }

        internal static void Stop()
        {
            if (!_started) return;
            _started = false;
            BasisNetworkPlayer.OnLocalPlayerJoined -= OnLocalPlayerJoined;
            BasisNetworkPlayer.OnLocalPlayerLeft -= OnLocalPlayerLeft;
            BasisNetworkPlayer.OnRemotePlayerLeft -= OnRemotePlayerLeft;
            Release();
        }

        /// <summary>Sends to the players in `recipients`, or to everyone but this player when it is null. false when there is no id yet (not connected).
        /// An EMPTY recipient list would reach everyone (the server treats it as no list): the caller sends nothing instead.</summary>
        internal static bool Send(byte[] buffer, DeliveryMethod method, ushort[] recipients = null)
        {
            if (!_hasId) return false;
            if (recipients != null && recipients.Length == 0) return false;
            BasisNetworkGenericMessages.OnNetworkMessageSend(_messageId, buffer, method, recipients);
            return true;
        }

        private static void OnLocalPlayerJoined(BasisNetworkPlayer player, BasisLocalPlayer local)
        {
            _generation++;
            Resolve();
        }

        private static void OnLocalPlayerLeft(BasisNetworkPlayer player, BasisLocalPlayer local)
        {
            Release();
            Action left = Left;
            if (left != null) left();
        }

        private static void OnRemotePlayerLeft(BasisNetworkPlayer player, BasisRemotePlayer remote)
        {
            Action<ushort> playerLeft = PlayerLeft;
            if (playerLeft != null && player != null) playerLeft(player.playerId);
        }

        private static async void Resolve()
        {
            if (_hasId || _resolving == _generation) return;
            int generation = _generation;
            _resolving = generation;
            BasisIdResolutionResult result = await BasisNetworkIdResolver.ResolveAsync(Identifier);
            if (!_started || _hasId || generation != _generation) return;   // stopped, or another connection since
            if (!result.Success)
            {
                _resolving = -1;
                BasisDebug.LogWarning("[Freehand] The network identifier '" + Identifier + "' could not be resolved.", BasisDebug.LogTag.Networking);
                return;
            }
            _messageId = result.Id;
            _hasId = true;
            BasisNetworkGenericMessages.RegisterHandler(_messageId, OnMessage);
            Action ready = Ready;
            if (ready != null) ready();
        }

        private static void Release()
        {
            _generation++;
            _resolving = -1;
            if (_hasId) BasisNetworkGenericMessages.UnregisterHandler(_messageId);
            _hasId = false;
            _messageId = 0;
        }

        private static void OnMessage(ushort playerId, byte[] buffer, DeliveryMethod method)
        {
            ReceivedHandler received = Received;
            if (received != null) received(playerId, buffer, method);
        }
    }
}
