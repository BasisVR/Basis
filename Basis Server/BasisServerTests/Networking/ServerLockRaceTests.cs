using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using Basis.Network.Core;
using Basis.Network.Server.Generic;
using BasisNetworking.InitialData;
using BasisPermissions;
using BasisNetworkServer;
using BasisServerHandle;
using K4os.Compression.LZ4;
using Xunit;

namespace BasisServerTests;

[Collection("BasisServer shared network statics")]
public class ServerLockRaceTests
{
    private static readonly TimeSpan StressBudget = TimeSpan.FromSeconds(4);

    private static int RaceUntilFailure(int maxIterations, Action setup, Action a, Action b, Func<bool> check)
    {
        using Barrier start = new Barrier(2);
        using Barrier done = new Barrier(2);
        bool stop = false;
        Thread other = new Thread(() =>
        {
            while (true)
            {
                start.SignalAndWait();
                if (Volatile.Read(ref stop))
                {
                    return;
                }
                b();
                done.SignalAndWait();
            }
        }) { IsBackground = true };
        other.Start();
        Stopwatch clock = Stopwatch.StartNew();
        int failures = 0;
        try
        {
            for (int i = 0; i < maxIterations && clock.Elapsed < StressBudget; i++)
            {
                setup();
                start.SignalAndWait();
                a();
                done.SignalAndWait();
                if (!check())
                {
                    failures++;
                    break;
                }
            }
        }
        finally
        {
            Volatile.Write(ref stop, true);
            start.SignalAndWait();
            other.Join();
        }
        return failures;
    }

    [Fact]
    public void P2P_LinkUpRacingTheOtherPeersDisconnect_LeavesNoOffloadedPair()
    {
        const int a = 41_001, b = 41_002;
        string token = string.Empty;
        int n = 0;
        try
        {
            int failures = RaceUntilFailure(200_000,
                () =>
                {
                    BasisServerP2PBroker.ResetForTests();
                    token = "race-" + (n++);
                    BasisServerP2PBroker.RegisterSessionForTests(token, a, b);
                    BasisServerP2PBroker.ApplyLinkUp(a, token);
                },
                () => BasisServerP2PBroker.ApplyLinkUp(b, token),
                () => BasisServerP2PBroker.RemovePeer(a),
                () => !BasisServerP2PBroker.IsP2POffloaded(a, b) && !BasisServerP2PBroker.HasOffloadedPairs);
            Assert.Equal(0, failures);
        }
        finally
        {
            BasisServerP2PBroker.ResetForTests();
        }
    }

    [Fact]
    public void P2P_LinkUpRacingLinkLost_LeavesNoOffloadedPair()
    {
        const int a = 41_011, b = 41_012;
        string token = string.Empty;
        int n = 0;
        try
        {
            int failures = RaceUntilFailure(200_000,
                () =>
                {
                    BasisServerP2PBroker.ResetForTests();
                    token = "lost-" + (n++);
                    BasisServerP2PBroker.RegisterSessionForTests(token, a, b);
                    BasisServerP2PBroker.ApplyLinkUp(a, token);
                },
                () => BasisServerP2PBroker.ApplyLinkUp(b, token),
                () => BasisServerP2PBroker.ApplyLinkLost(a, token, b),
                () => !BasisServerP2PBroker.IsP2POffloaded(a, b));
            Assert.Equal(0, failures);
        }
        finally
        {
            BasisServerP2PBroker.ResetForTests();
        }
    }

    private static int CountOn(FakeNetPeer peer, byte channel)
    {
        lock (peer.Sent)
        {
            return peer.Sent.FindAll(s => s.Channel == channel).Count;
        }
    }

    [Fact]
    public void JoinBroadcast_JoinQueuedAfterItsOwnLeave_IsNotAnnounced()
    {
        using var scope = new ServerStaticsScope();
        BasisServerHandleEvents.JoinBroadcast.Stop();
        FakeNetPeer observer = LifecycleSupport.Peer(LifecycleSupport.NextPeerId());
        int joiner = LifecycleSupport.NextPeerId();
        try
        {
            NetworkServer.AuthenticatedPeers[observer.Id] = observer;
            NetworkServer.RebuildPeerSnapshot();
            BasisServerHandleEvents.JoinBroadcast.RegisterPeer(observer.Id, BasisServerHandleEvents.JoinBroadcast.NextSeq());
            BasisServerHandleEvents.JoinBroadcast.RegisterPeer(joiner, BasisServerHandleEvents.JoinBroadcast.NextSeq());

            BasisServerHandleEvents.JoinBroadcast.UnregisterPeer(joiner);
            BasisServerHandleEvents.JoinBroadcast.EnqueueLeave(joiner);
            BasisServerHandleEvents.JoinBroadcast.Enqueue(BasisServerHandleEvents.JoinBroadcast.RegisteredSeqFor(joiner), joiner, new byte[] { 1, 2, 3 });
            BasisServerHandleEvents.JoinBroadcast.Flush();
            BasisServerHandleEvents.JoinBroadcast.Flush();

            Assert.Equal(0, CountOn(observer, BasisNetworkCommons.CreateRemotePlayersForNewPeerChannel));
        }
        finally
        {
            BasisServerHandleEvents.JoinBroadcast.Stop();
        }
    }

    [Fact]
    public void JoinBroadcast_LeaveRacingTheFlush_NeverOvertakesItsJoin()
    {
        using var scope = new ServerStaticsScope();
        BasisServerHandleEvents.JoinBroadcast.Stop();
        FakeNetPeer observer = LifecycleSupport.Peer(LifecycleSupport.NextPeerId());
        try
        {
            NetworkServer.AuthenticatedPeers[observer.Id] = observer;
            NetworkServer.RebuildPeerSnapshot();
            BasisServerHandleEvents.JoinBroadcast.RegisterPeer(observer.Id, BasisServerHandleEvents.JoinBroadcast.NextSeq());
            int joiner = 0;
            int failures = RaceUntilFailure(400_000,
                () =>
                {
                    lock (observer.Sent)
                    {
                        observer.Sent.Clear();
                    }
                    joiner = 50_000 + (joiner + 1) % 10_000;
                    BasisServerHandleEvents.JoinBroadcast.RegisterPeer(joiner, BasisServerHandleEvents.JoinBroadcast.NextSeq());
                    BasisServerHandleEvents.JoinBroadcast.Enqueue(BasisServerHandleEvents.JoinBroadcast.RegisteredSeqFor(joiner), joiner, new byte[] { 7 });
                },
                () => BasisServerHandleEvents.JoinBroadcast.Flush(),
                () =>
                {
                    BasisServerHandleEvents.JoinBroadcast.UnregisterPeer(joiner);
                    BasisServerHandleEvents.JoinBroadcast.EnqueueLeave(joiner);
                },
                () =>
                {
                    BasisServerHandleEvents.JoinBroadcast.Flush();
                    lock (observer.Sent)
                    {
                        int join = observer.Sent.FindIndex(s => s.Channel == BasisNetworkCommons.CreateRemotePlayersForNewPeerChannel);
                        int leave = observer.Sent.FindIndex(s => s.Channel == BasisNetworkCommons.DisconnectionChannel);
                        return join < 0 || leave > join;
                    }
                });
            Assert.Equal(0, failures);
        }
        finally
        {
            BasisServerHandleEvents.JoinBroadcast.Stop();
        }
    }

    [Fact]
    public void ImageReplay_EnqueueRacingThePumpRetiringAJob_DeliversEveryPayload()
    {
        using var scope = new ServerStaticsScope();
        NetworkServer.Configuration = new Configuration { ImageShareDownloadMegabitsPerSecond = 100_000 };
        FakeNetPeer peer = LifecycleSupport.Peer(LifecycleSupport.NextPeerId());
        Action<NetPeer, ushort, byte[]> previousSend = BasisImageBandwidthGovernor.SendPayload;
        long sent = 0, queued = 0;
        BasisImageBandwidthGovernor.Reset();
        BasisImageBandwidthGovernor.AutoPump = false;
        BasisImageBandwidthGovernor.SendPayload = (_, _, _) => Interlocked.Increment(ref sent);
        try
        {
            int failures = RaceUntilFailure(200_000,
                () =>
                {
                    BasisImageBandwidthGovernor.EnqueueReplay(peer, new List<BasisImageBandwidthGovernor.PendingPayload> { new BasisImageBandwidthGovernor.PendingPayload(1, new byte[] { 1 }) });
                    queued++;
                },
                () => BasisImageBandwidthGovernor.PumpOnceForTests(),
                () => BasisImageBandwidthGovernor.EnqueueReplay(peer, new List<BasisImageBandwidthGovernor.PendingPayload> { new BasisImageBandwidthGovernor.PendingPayload(1, new byte[] { 2 }) }),
                () =>
                {
                    queued++;
                    for (int i = 0; i < 4 && BasisImageBandwidthGovernor.HasPendingReplay(peer.Id); i++)
                    {
                        BasisImageBandwidthGovernor.PumpOnceForTests();
                    }
                    return Interlocked.Read(ref sent) == queued;
                });
            Assert.Equal(0, failures);
        }
        finally
        {
            BasisImageBandwidthGovernor.SendPayload = previousSend;
            BasisImageBandwidthGovernor.Reset();
        }
    }

    private static bool IsWholeLibraryWire(byte[] data)
    {
        if (data.Length < 4)
        {
            return false;
        }
        int rawLen = data[0] | (data[1] << 8);
        int compressedLen = data[2] | (data[3] << 8);
        byte[] raw;
        if (compressedLen == 0)
        {
            if (data.Length != 4 + rawLen)
            {
                return false;
            }
            raw = data.AsSpan(4).ToArray();
        }
        else
        {
            if (data.Length != 4 + compressedLen)
            {
                return false;
            }
            raw = new byte[rawLen];
            if (LZ4Codec.Decode(data.AsSpan(4, compressedLen), raw) != rawLen)
            {
                return false;
            }
        }
        try
        {
            NetDataReader reader = new NetDataReader(raw);
            int count = reader.GetUShort();
            if (count != 1 && count != 3)
            {
                return false;
            }
            for (int i = 0; i < count; i++)
            {
                reader.GetByte();
                string url = reader.GetString();
                reader.GetString();
                if (!url.StartsWith("https://library.test/", StringComparison.Ordinal))
                {
                    return false;
                }
            }
            return reader.AvailableBytes == 0;
        }
        catch (Exception)
        {
            return false;
        }
    }

    [Fact]
    public void ServerLibrary_JoinRacingALibraryRebuild_AlwaysSendsAWholeWire()
    {
        using var scope = new ServerStaticsScope();
        List<BasisDefaultLibraryConfiguration> previous = BasisDefaultLibraryLoader.LoadedItems;
        List<BasisDefaultLibraryConfiguration> small = new List<BasisDefaultLibraryConfiguration>
        {
            new BasisDefaultLibraryConfiguration { Mode = 1, Url = "https://library.test/a" },
        };
        List<BasisDefaultLibraryConfiguration> large = new List<BasisDefaultLibraryConfiguration>();
        for (int i = 0; i < 3; i++)
        {
            large.Add(new BasisDefaultLibraryConfiguration { Mode = 2, Url = "https://library.test/" + new string((char)('b' + i), 300 + 40 * i) });
        }
        FakeNetPeer joiner = LifecycleSupport.Peer(LifecycleSupport.NextPeerId());
        bool stop = false;
        int torn = 0;
        NetworkServer.RebuildPeerSnapshot();
        Thread admin = new Thread(() =>
        {
            for (int i = 0; !Volatile.Read(ref stop); i++)
            {
                BasisDefaultLibraryLoader.LoadedItems = (i & 1) == 0 ? large : small;
                BasisNetworkServerLibrary.BroadcastLibraryToAll();
            }
        }) { IsBackground = true };
        try
        {
            BasisDefaultLibraryLoader.LoadedItems = large;
            BasisNetworkServerLibrary.BroadcastLibraryToAll();
            admin.Start();
            Stopwatch clock = Stopwatch.StartNew();
            while (clock.Elapsed < StressBudget && torn == 0)
            {
                BasisNetworkServerLibrary.SendLibraryToPeer(joiner);
                lock (joiner.Sent)
                {
                    foreach ((byte[] data, byte _, DeliveryMethod _) in joiner.Sent)
                    {
                        if (!IsWholeLibraryWire(data))
                        {
                            torn++;
                        }
                    }
                    joiner.Sent.Clear();
                }
            }
        }
        finally
        {
            Volatile.Write(ref stop, true);
            if (admin.IsAlive)
            {
                admin.Join();
            }
            BasisDefaultLibraryLoader.LoadedItems = previous;
            BasisNetworkServerLibrary.BroadcastLibraryToAll();
        }
        Assert.Equal(0, torn);
    }

    [Fact]
    public void Permissions_ChangeDuringASave_IsStillSavedByTheFlush()
    {
        string dir = Path.Combine(Path.GetTempPath(), "basis-permrace-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "permissions.xml");
        PermissionManager manager = new PermissionManager { SaveDebounceMs = 60_000 };
        manager.SetXmlPath(path);
        int n = 0;
        string uuid = string.Empty;
        try
        {
            manager.SaveToXml();
            int failures = RaceUntilFailure(2_000,
                () => uuid = "perm-race-" + (n++),
                () => manager.SaveToXml(),
                () => manager.AddUserToGroup(uuid, "racers"),
                () =>
                {
                    manager.FlushPendingSave();
                    PermissionManager reloaded = new PermissionManager();
                    reloaded.LoadFromXml(path);
                    return reloaded.IsInGroup(uuid, "racers");
                });
            Assert.Equal(0, failures);
        }
        finally
        {
            manager.FlushPendingSave();
            Directory.Delete(dir, true);
        }
    }
}
