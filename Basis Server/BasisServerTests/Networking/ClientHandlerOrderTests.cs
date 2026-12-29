using System.Net;
using Basis.Network.Core;
using Xunit;

namespace BasisServerTests;

/// <summary>
/// A server can answer before StartClient has returned (host mode, the same PC, a LAN). The transport here
/// answers inside Connect, the earliest there is: the login challenge still has to reach a handler, and
/// that handler has to be able to seal its answer.
/// </summary>
public class ClientHandlerOrderTests
{
    private const string StackId = "test-answers-at-once";

    private sealed class SealingPeer : NetPeer
    {
        public readonly List<string> Calls = new();

        public int Id => 0;
        public IPAddress Address => IPAddress.Loopback;
        public int RemoteId => 0;
        public int RoundTripTime => 0;
        public float TimeSinceLastPacket => 0f;
        public long RemoteTimeDelta => 0;
        public int Mtu => 1200;
        public object Tag { get; set; } = new();

        public void Disconnect() { }
        public void Disconnect(byte[] b) { }
        public void DisconnectForce() { }
        public int GetPacketsCountInQueue(byte channel, DeliveryMethod deliveryMethod) => 0;
        public void Send(byte[] data, byte channelNumber, DeliveryMethod deliveryMethod) { }
        public void Send(NetDataWriter data, byte channelNumber, DeliveryMethod deliveryMethod) { }
        public void SendUnreliableRawMerge(byte[] data, int offset, int length, byte channelNumber, int patchOffset = -1, byte patchValue = 0) { }

        public void ExpectSealedOutbound() => Calls.Add("expect");

        public bool SealOutbound(byte[] key)
        {
            Calls.Add("seal");
            return true;
        }
    }

    private sealed class AnswersAtOnce : NetManager
    {
        public readonly SealingPeer Peer = new();
        private readonly EventBasedNetListener _listener;

        public AnswersAtOnce(EventBasedNetListener listener) => _listener = listener;

        public NetStatistics Statistics { get; } = new();
        public int ConnectedPeersCount => 1;

        public void Start(IPAddress IPv4Address, IPAddress IPv6Address, int SetPort) { }
        public void Stop() { }
        public bool SendUnconnectedMessage(NetDataWriter writer, IPEndPoint remoteEndPoint) => false;

        public NetPeer Connect(string sIP, int port, NetDataWriter Writer)
        {
            _listener.RaisePeerConnected(Peer);
            _listener.RaiseNetworkReceive(Peer, new NetPacketReader(new byte[] { 7 }, 0, 1, () => { }), BasisNetworkCommons.AuthIdentityChannel, DeliveryMethod.ReliableOrdered);
            return Peer;
        }
    }

    [Fact]
    public void AnAnswerInsideConnect_ReachesTheHandlers_AndCanBeSealed()
    {
        BasisNetworkStackRegistry.Register(StackId, StackId, (listener, _) => new AnswersAtOnce(listener));
        BasisCryptoHandshake.GenerateKeyPair(out _, out byte[] serverPublic);
        var client = new NetworkClient();
        var order = new List<string>();
        bool isSealed = false;

        NetPeer peer = client.StartClient("127.0.0.1", 1, LifecycleSupport.MakeReady("did:test", "Connie"), new byte[] { 1 },
            BasisNetworkApplication.DefaultCompanyName, BasisNetworkApplication.DefaultProductName,
            new Configuration { NetworkStackId = StackId, HasFileSupport = false },
            attachHandlers: listener =>
            {
                listener.PeerConnectedEvent += _ => order.Add("connected");
                listener.NetworkReceiveEvent += (_, reader, channel, _) =>
                {
                    order.Add("message " + channel);
                    isSealed = client.TrySealToServer(serverPublic);
                    reader.Recycle(true);
                };
            });

        Assert.Equal(new[] { "connected", "message " + BasisNetworkCommons.AuthIdentityChannel }, order);
        Assert.True(isSealed);
        Assert.Equal(new[] { "expect", "seal" }, Assert.IsType<SealingPeer>(peer).Calls);
    }
}
