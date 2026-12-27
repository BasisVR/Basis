using Basis.Network.Core;
using BasisNetworkServer.BasisNetworking;
using BasisNetworkServer.Security;

namespace BasisNetworkServer
{
    /// <summary>
    /// Relay for camera follow-puck sharing on <see cref="BasisNetworkCommons.EventsChannel"/> with sub-byte
    /// <see cref="BasisNetworkCommons.EventType_CameraPuckShare"/>. The owner's Shared flag lives on its
    /// <see cref="CameraPIPState"/>; Move and Release from a grabber reach the owner only while that flag is set.
    /// </summary>
    public static class BasisNetworkHandleCameraPuckShare
    {
        private const int PoseBytes = 7 * sizeof(float);
        private static readonly BasisPeerRateLimiter MoveLimiter = new BasisPeerRateLimiter(40f, 60f), StateLimiter = new BasisPeerRateLimiter(10f, 20f);
        public static void WriteShared(NetDataWriter writer, ushort ownerId, bool shared)
        {
            writer.Put(BasisNetworkCommons.EventType_CameraPuckShare);
            writer.Put(BasisNetworkCommons.CameraPuckShareOp_Shared);
            writer.Put(ownerId);
            writer.Put(shared ? (byte)1 : (byte)0);
        }
        public static void HandleEvent(NetPacketReader reader, NetPeer peer, byte eventType)
        {
            if (reader.AvailableBytes < 2)
            {
                reader.Recycle();
                return;
            }
            byte op = reader.GetByte();
            switch (op)
            {
                case BasisNetworkCommons.CameraPuckShareOp_Shared:
                {
                    bool shared = reader.GetByte() != 0;
                    reader.Recycle();
                    if (!StateLimiter.TryConsume(peer) || !NetworkServer.AuthenticatedPeers.TryGetValue(peer.Id, out NetPeer current) || !current.Equals(peer))
                    {
                        return;
                    }
                    CameraPIPState state = BasisNetworkPIPCamera.PIPStates.GetOrAdd(peer.Id, _ => new CameraPIPState());
                    if (state.PuckShared == shared)
                    {
                        return;
                    }
                    state.PuckShared = shared;
                    NetDataWriter writer = NetworkServer.RentWriter();
                    WriteShared(writer, (ushort)peer.Id, shared);
                    NetworkServer.BroadcastMessageToClients(writer, BasisNetworkCommons.EventsChannel, peer, NetworkServer.PeerSnapshot, DeliveryMethod.ReliableOrdered);
                    NetworkServer.ReturnWriter(writer);
                    break;
                }
                case BasisNetworkCommons.CameraPuckShareOp_Move:
                {
                    if (reader.AvailableBytes < 2 + PoseBytes)
                    {
                        reader.Recycle();
                        return;
                    }
                    ushort ownerId = reader.GetUShort();
                    float px = reader.GetFloat(), py = reader.GetFloat(), pz = reader.GetFloat(), rx = reader.GetFloat(), ry = reader.GetFloat(), rz = reader.GetFloat(), rw = reader.GetFloat();
                    reader.Recycle();
                    if (!MoveLimiter.TryConsume(peer) || !TryGetSharedOwner(peer, ownerId, true, out NetPeer ownerPeer))
                    {
                        return;
                    }
                    NetDataWriter writer = NetworkServer.RentWriter();
                    writer.Put(eventType);
                    writer.Put(op);
                    writer.Put((ushort)peer.Id);
                    writer.Put(px);
                    writer.Put(py);
                    writer.Put(pz);
                    writer.Put(rx);
                    writer.Put(ry);
                    writer.Put(rz);
                    writer.Put(rw);
                    NetworkServer.TrySend(ownerPeer, writer, BasisNetworkCommons.EventsChannel, DeliveryMethod.Sequenced);
                    NetworkServer.ReturnWriter(writer);
                    break;
                }
                case BasisNetworkCommons.CameraPuckShareOp_Release:
                {
                    if (reader.AvailableBytes < 2)
                    {
                        reader.Recycle();
                        return;
                    }
                    ushort ownerId = reader.GetUShort();
                    reader.Recycle();
                    if (!StateLimiter.TryConsume(peer) || !TryGetSharedOwner(peer, ownerId, false, out NetPeer ownerPeer))
                    {
                        return;
                    }
                    NetDataWriter writer = NetworkServer.RentWriter();
                    writer.Put(eventType);
                    writer.Put(op);
                    writer.Put((ushort)peer.Id);
                    NetworkServer.TrySend(ownerPeer, writer, BasisNetworkCommons.EventsChannel, DeliveryMethod.ReliableOrdered);
                    NetworkServer.ReturnWriter(writer);
                    break;
                }
                default:
                    reader.Recycle();
                    break;
            }
        }
        private static bool TryGetSharedOwner(NetPeer grabber, ushort ownerId, bool requireShared, out NetPeer ownerPeer)
        {
            ownerPeer = null;
            if (ownerId == grabber.Id || !BasisNetworkPIPCamera.PIPStates.TryGetValue(ownerId, out CameraPIPState state) || !state.IsActive || (requireShared && !state.PuckShared))
            {
                return false;
            }
            return NetworkServer.AuthenticatedPeers.TryGetValue(ownerId, out ownerPeer);
        }
    }
}
