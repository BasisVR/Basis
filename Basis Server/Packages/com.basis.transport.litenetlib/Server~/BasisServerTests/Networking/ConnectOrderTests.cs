using LiteNetLib;
using LiteNetLib.Layers;
using LiteNetLib.Utils;
using System.Net;
using Xunit;

namespace BasisServerTests;

/// <summary>
/// The peer has to be registered before its connection request goes out: an accept that arrives earlier
/// finds no peer and is dropped, and the client then connects only at its next retry.
/// </summary>
public class ConnectOrderTests
{
    private sealed class FirstSendLayer : PacketLayerBase
    {
        public NetManager Owner = null!;
        public bool? PeerWasRegistered;

        public FirstSendLayer() : base(0) { }

        public override void ProcessInboundPacket(ref IPEndPoint endPoint, ref byte[] data, ref int length)
        {
        }

        public override void ProcessOutBoundPacket(ref IPEndPoint endPoint, ref byte[] data, ref int offset, ref int length)
        {
            PeerWasRegistered ??= Owner.FirstPeer != null;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheConnectRequest_LeavesAfterThePeerIsRegistered(bool fromSpan)
    {
        var layer = new FirstSendLayer();
        var client = new NetManager(new EventBasedNetListener(), layer);
        layer.Owner = client;
        try
        {
            Assert.True(client.Start(0));
            var target = new IPEndPoint(IPAddress.Loopback, 9);
            NetDataWriter key = NetDataWriter.FromString("order");
            NetPeer peer = fromSpan
                ? client.Connect(target, new ReadOnlySpan<byte>(key.Data, 0, key.Length))
                : client.Connect(target, key);

            Assert.NotNull(peer);
            Assert.True(layer.PeerWasRegistered);
        }
        finally
        {
            client.Stop();
        }
    }
}
