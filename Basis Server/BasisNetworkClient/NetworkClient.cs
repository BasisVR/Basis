using System;
using Basis.Network.Core;

using static Basis.Network.Core.Serializable.SerializableBasis;
using static SerializableBasis;
public class NetworkClient
{
    public  NetManager client;
    public EventBasedNetListener listener;
    private NetPeer peer;
    private bool IsInUse;
    // This connection's X25519 key. DID login signs over the public half, and what the client sends
    // after login is sealed with the key derived from it, so the login cannot be used by a relay.
    private byte[] ConnectionPrivateKey;
    public byte[] ConnectionPublicKey;
    public byte[] ConnectionPayloadHash;
    public ushort ProtocolVersion;
    /// <summary>
    /// initial data is typically the 
    /// </summary> 
    /// <param name="IP"></param>
    /// <param name="port"></param>
    /// <param name="ReadyMessage"></param>
    /// <param name="attachHandlers">
    /// Called with the new listener before anything is sent. A transport that raises its events from its
    /// own thread can deliver the server's login challenge before this method returns, and an event
    /// without a handler is lost, so the handlers belong here.
    /// </param>
    public NetPeer StartClient(string IP, int port, ReadyMessage ReadyMessage, byte[] AuthenticationMessage, string CompanyName, string ProductName, Configuration Configuration, bool manualMode = false, ushort protocolVersion = 0, Action<EventBasedNetListener> attachHandlers = null)
    {
        if (IsInUse == false)
        {
            listener = new EventBasedNetListener();
            // The challenge is answered through this peer, possibly before Connect has returned it.
            listener.PeerConnectedEvent += connected =>
            {
                peer = connected;
                connected.ExpectSealedOutbound();
            };
            attachHandlers?.Invoke(listener);
            client = BasisNetworkStackRegistry.Create(Configuration.NetworkStackId, listener, Configuration);
            if (manualMode)
                client.StartManual();
            else
                client.Start();
            NetDataWriter Writer = new NetDataWriter(true,12);
            //this is the only time we dont put key!
            ProtocolVersion = protocolVersion != 0 ? protocolVersion : BasisNetworkVersion.ServerVersion;
            Writer.Put(ProtocolVersion);
            BasisNetworkApplication.Write(Writer, CompanyName, ProductName);
            BytesMessage AuthBytes = new BytesMessage();
            AuthBytes.Serialize(Writer, AuthenticationMessage);
            int PayloadStart = Writer.Length;
            BasisCryptoHandshake.GenerateKeyPair(out ConnectionPrivateKey, out ConnectionPublicKey);
            AuthBytes.Serialize(Writer, ConnectionPublicKey);
            ReadyMessage.Serialize(Writer);
            Writer.Put(BasisNetworkVersion.ClientCapabilities);
            ConnectionPayloadHash = BasisDidLoginTranscript.HashConnectionPayload(Writer.Data, PayloadStart, Writer.Length - PayloadStart);
            // Set first: a refusal can already have been handled, and cleared it, before Connect returns.
            IsInUse = true;
            try
            {
                peer = client.Connect(IP, port, Writer);
            }
            catch
            {
                IsInUse = false;
                throw;
            }
            return peer;
        }
        else
        {
            BNL.LogError("Call Shutdown First!");
            return null;
        }
    }
    /// <summary>
    /// Derives the client-to-server key from the server's X25519 key and seals everything sent
    /// to the server with it from now on. Call once per connection, after signing the login.
    /// </summary>
    public bool TrySealToServer(byte[] ServerEphemeralPublic)
    {
        byte[] PrivateKey = ConnectionPrivateKey;
        ConnectionPrivateKey = null;
        if (peer == null || PrivateKey == null)
        {
            return false;
        }
        if (!BasisCryptoHandshake.DeriveClientKey(PrivateKey, ConnectionPublicKey, ServerEphemeralPublic, out byte[] Key))
        {
            return false;
        }
        return peer.SealOutbound(Key);
    }
    public void Poll()
    {
        client?.PollEvents();
    }
    public void Update(float elapsedMilliseconds)
    {
        client?.ManualUpdate(elapsedMilliseconds);
    }
    public void Disconnect()
    {
        BNL.Log("Client Called Disconnect from server");
        NotifyServerOfDeparture();
        Shutdown();
        BNL.Log("Worker thread stopped.");
    }
    /// <summary>
    /// Tells the server this client is leaving, and does nothing else.
    ///
    /// <para>Split out from <see cref="Shutdown"/> because the two costs are nothing alike. This
    /// writes one datagram straight to the socket and returns; shutting the transport down closes
    /// the socket and joins its logic thread. Anything stopping a whole population has to get
    /// every one of these out before it starts paying for the teardown, or the last clients are
    /// still queued behind thread joins when the process is killed and the server is left to time
    /// them out one by one.</para>
    /// </summary>
    public void NotifyServerOfDeparture()
    {
        IsInUse = false;
        peer?.Disconnect();
    }
    /// <summary>Closes the socket and joins the transport's threads.</summary>
    public void Shutdown()
    {
        client?.Stop();
    }
}
