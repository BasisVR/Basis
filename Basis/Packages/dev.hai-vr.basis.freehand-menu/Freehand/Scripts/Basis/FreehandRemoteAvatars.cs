using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Networking;
using Basis.Scripts.Networking.Receivers;

namespace HVR.Freehand.Internal
{
    // The other players as Basis sees them, for the menus of the other players: whether a player's avatar is hidden because of the distance-based or the
    // crowd-based (maximum visible avatars) reductions. Their menus are then not shown, and not asked for. An avatar hidden for any other reason (a failed
    // download, the performance limits, hidden by hand) does not count: its menu shows normally.
    internal static class FreehandRemoteAvatars
    {
        // Basis' own list of the remote players (an array it keeps; no allocation).
        internal static int Count { get { return BasisNetworkPlayers.ReceiverCount; } }

        internal static ushort IdAt(int index)
        {
            return BasisNetworkPlayers.ReceiversSnapshot[index].playerId;
        }

        internal static bool HiddenByRangeAt(int index)
        {
            BasisNetworkReceiver receiver = BasisNetworkPlayers.ReceiversSnapshot[index];
            return receiver != null && HiddenByRange(receiver.RemotePlayer);
        }

        internal static bool HiddenByRange(ushort playerId)
        {
            return BasisNetworkPlayers.RemotePlayers.TryGetValue(playerId, out BasisRemotePlayer remote) && HiddenByRange(remote);
        }

        // Out of the avatar range or past the visible-avatar cap: Basis clears InAvatarRange for both (BasisDistanceJob, BasisAvatarCapJob), unless the player's avatar is always loaded.
        private static bool HiddenByRange(BasisRemotePlayer remote)
        {
            return remote != null && !remote.InAvatarRange && !remote.AvatarAlwaysLoaded;
        }
    }
}
