using System;
using System.Collections.Generic;
using Basis.Scripts.Networking.NetworkedAvatar;
using Basis.Scripts.Networking.Receivers;
using NUnit.Framework;
using Unity.Mathematics;

namespace Basis.Tests.Sync
{
    /// <summary>What a remote player looks like over a link that loses, delays, reorders or repeats frames: a walk at a steady 1.5 m/s.</summary>
    public class BasisRemotePosePlaybackTests
    {
        private const double SendSeconds = 0.05, FrameSeconds = 1 / 90.0, Way = 0.04;
        private const float Speed = 1.5f;
        private static readonly double[] Lost = Array.Empty<double>();

        private readonly List<BasisRemotePosePlayback> _playbacks = new List<BasisRemotePosePlayback>();

        [TearDown]
        public void TearDown()
        {
            foreach (BasisRemotePosePlayback playback in _playbacks)
            {
                playback.Reset();
            }
            _playbacks.Clear();
        }

        private sealed class Played
        {
            public readonly List<double> Times = new List<double>();
            public readonly List<float> X = new List<float>();
            public BasisRemotePosePlayback Playback;

            /// <summary>The slowest and the fastest the walk was shown, over 50 ms, from <paramref name="from"/> seconds on.</summary>
            public (float Slowest, float Fastest) Speeds(double from)
            {
                float slowest = float.MaxValue, fastest = 0f;
                for (int i = 5; i < Times.Count; i++)
                {
                    if (Times[i] < from)
                    {
                        continue;
                    }
                    float speed = (X[i] - X[i - 5]) / (float)(Times[i] - Times[i - 5]);
                    slowest = math.min(slowest, speed);
                    fastest = math.max(fastest, speed);
                }
                return (slowest, fastest);
            }

            public float Behind(double at)
            {
                int i = Times.FindIndex(t => t >= at);
                return (float)Times[i] - X[i] / Speed;
            }
        }

        private static BasisAvatarBuffer Frame(byte sequence, float x, double receivedAt = 0, double interval = SendSeconds)
        {
            BasisAvatarBuffer frame = BasisAvatarBufferPool.Get();
            frame.Sequence = sequence;
            frame.SecondsInterval = interval;
            frame.Position = new float3(x, 0.9f, 0f);
            frame.ReceivedAt = receivedAt;
            for (int i = 0; i < BasisAvatarBuffer.BoneCount; i++)
            {
                frame.BoneRotations[i] = quaternion.identity;
            }
            return frame;
        }

        private BasisRemotePosePlayback NewPlayback()
        {
            BasisRemotePosePlayback playback = new BasisRemotePosePlayback();
            _playbacks.Add(playback);
            return playback;
        }

        private static float ShownX(BasisRemotePosePlayback playback) => math.lerp(playback.Current.Position.x, playback.Next.Position.x, (float)math.max(0.0, playback.InterpolationTime));

        /// <summary>Plays the walk; <paramref name="deliver"/> gives a frame's delays on the way (none: lost), <paramref name="walked"/> the walk's own time.</summary>
        private Played Play(double seconds, Func<int, double[]> deliver, Func<double, double> walked = null, Func<double, bool> sends = null, int label = 50)
        {
            List<(double At, int Order, byte Sequence, float X)> packets = new List<(double, int, byte, float)>();
            int sequence = 0;
            for (int i = 0; i * SendSeconds < seconds; i++)
            {
                double sent = i * SendSeconds;
                if (sends != null && !sends(sent))
                {
                    continue;
                }
                sequence++;
                float x = (float)(walked != null ? walked(sent) : sent) * Speed;
                foreach (double delay in deliver(sequence))
                {
                    packets.Add((sent + delay, packets.Count, (byte)sequence, x));
                }
            }
            packets.Sort((a, b) => a.At != b.At ? a.At.CompareTo(b.At) : a.Order.CompareTo(b.Order));
            Played played = new Played { Playback = NewPlayback() };
            int next = 0;
            for (double now = FrameSeconds; now < seconds; now += FrameSeconds)
            {
                while (next < packets.Count && packets[next].At <= now)
                {
                    var packet = packets[next++];
                    played.Playback.Enqueue(Frame(packet.Sequence, packet.X, 100 + packet.At, label / 1000.0), 100 + now);
                }
                if (played.Playback.Advance(FrameSeconds, false, 100 + now))
                {
                    played.Times.Add(now);
                    played.X.Add(ShownX(played.Playback));
                }
            }
            return played;
        }

        [Test]
        public void AnOvertakenFrameIsPlayedAndRepeatsAndStaleOnesAreDropped()
        {
            BasisRemotePosePlayback playback = NewPlayback();
            playback.Enqueue(Frame(0, 0f), 100);
            playback.Enqueue(Frame(1, 0.1f), 100);
            playback.Enqueue(Frame(3, 0.3f), 100);
            playback.Enqueue(Frame(2, 0.2f), 100);
            playback.Enqueue(Frame(3, 0.3f), 100);
            playback.Enqueue(Frame(200, 9f), 100);
            Assert.That(playback.StagedCount, Is.EqualTo(4));

            float last = 0f;
            for (int i = 0; i < 40; i++)
            {
                Assert.That(playback.Advance(1 / 60.0, false, 100 + (i + 1) / 60.0), Is.True);
                float x = ShownX(playback);
                Assert.That(x, Is.GreaterThanOrEqualTo(last - 1e-5f));
                last = x;
            }
            Assert.That(last, Is.EqualTo(0.3f).Within(1e-4f));
        }

        [Test]
        public void StagingIsBoundedAndKeepsTheNewestFrames()
        {
            BasisRemotePosePlayback playback = NewPlayback();
            for (int i = 0; i < 200; i++)
            {
                playback.Enqueue(Frame((byte)i, i), 100 + i * SendSeconds);
            }
            Assert.That(playback.StagedCount, Is.EqualTo(BasisNetworkReceiver.BufferCapacityBeforeCleanup));
            Assert.That(playback.Advance(FrameSeconds, false, 110), Is.True);
            Assert.That(playback.Current.Sequence, Is.EqualTo(200 - BasisNetworkReceiver.BufferCapacityBeforeCleanup));
        }

        [Test]
        public void AnEvenLinkStaysOnTheFrameCount()
        {
            Played played = Play(20, _ => new[] { Way });
            Assert.That(played.Playback.Rough, Is.False);
            Assert.That(played.Playback.JitterDepth, Is.EqualTo((float)BasisNetworkReceiver.MinJitterDepth));
            (float slowest, float fastest) = played.Speeds(3);
            Assert.That(slowest, Is.InRange(Speed * 0.98f, Speed * 1.001f));
            Assert.That(fastest, Is.InRange(Speed * 0.999f, Speed * 1.02f));
        }

        [Test]
        public void ALostFrameIsCrossedAtTheWalkersOwnPace()
        {
            Played played = Play(20, i => i % 9 == 0 ? Lost : new[] { Way });
            (float slowest, float fastest) = played.Speeds(4);
            Assert.That(slowest, Is.InRange(Speed * 0.85f, Speed * 1.05f));
            Assert.That(fastest, Is.InRange(Speed * 0.95f, Speed * 1.15f));
        }

        [Test]
        public void ALongSilenceIsNotStretched([Values(5, 40, 100)] int lost)
        {
            BasisRemotePosePlayback playback = NewPlayback();
            for (int i = 0; i < 4; i++)
            {
                playback.Enqueue(Frame((byte)i, i * 0.1f), 100 + i * SendSeconds);
            }
            playback.Enqueue(Frame((byte)(4 + lost), (4 + lost) * 0.1f), 100 + (4 + lost) * SendSeconds);
            double longest = 0;
            BasisAvatarBuffer current = null;
            for (int i = 0; i < 200; i++)
            {
                playback.Advance(FrameSeconds, false, 100 + (4 + lost) * SendSeconds + i * FrameSeconds);
                if (!ReferenceEquals(current, playback.Current))
                {
                    current = playback.Current;
                    longest = math.max(longest, playback.Next.ServerTimeSeconds - current.ServerTimeSeconds);
                }
            }
            Assert.That(longest, Is.LessThanOrEqualTo(0.5 + 1e-6));
        }

        [TestCase(57)]
        [TestCase(60)]
        [TestCase(80)]
        [TestCase(120)]
        public void APlayerFurtherOffIsShownNoLaterThanTheirIntervalAsksFor(int label)
        {
            // The server holds a distant player's frames to their interval, which the sender's 50 ms do not divide: it sends the newest
            // one each time and skips the rest.
            Dictionary<int, double> sentAt = new Dictionary<int, double>();
            double last = -1;
            int newest = 0;
            for (double now = 0; now < 40; now += 0.004)
            {
                int sequence = (int)Math.Floor(now / SendSeconds + 1e-9) + 1;
                if (sequence > newest && now - last >= label / 1000.0)
                {
                    newest = sequence;
                    last = now;
                    sentAt[sequence] = now - (sequence - 1) * SendSeconds;
                }
            }
            Played played = Play(40, i => sentAt.TryGetValue(i, out double held) ? new[] { Way + held } : Lost, label: label);
            // The way, the wait for the server's next turn, the longest step between two frames, and a margin.
            Assert.That((double)played.Behind(38), Is.InRange(0.0, Way + 0.05 + Math.Ceiling(label / 50.0) * SendSeconds + 0.02));
            (float slowest, float fastest) = played.Speeds(15);
            // The server's uneven steps are half evened out, which costs the walk some of its true pace.
            Assert.That(slowest, Is.InRange(Speed * 0.7f, Speed * 1.02f));
            Assert.That(fastest, Is.InRange(Speed * 0.98f, Speed * 1.3f));
        }

        /// <summary>The walk seen from <paramref name="metres"/> away: frames at the distance's interval, labelled up to 910 ms, every sixth number skipped at full rate.</summary>
        private Played PlayFrom(Func<double, double> metres, double seconds)
        {
            Played played = new Played { Playback = NewPlayback() };
            double next = 0;
            int sequence = 0;
            for (double now = FrameSeconds; now < seconds; now += FrameSeconds)
            {
                double interval = Math.Min(SendSeconds * (1 + metres(now) * metres(now) * 0.005), 2.55);
                if (now >= next || next > now + interval)
                {
                    next = now + interval;
                    sequence++;
                    if (interval > SendSeconds * 1.2 || sequence % 6 != 0)
                    {
                        played.Playback.Enqueue(Frame((byte)sequence, (float)now * Speed, 100 + now, Math.Min(interval, 0.91)), 100 + now);
                    }
                }
                if (played.Playback.Advance(FrameSeconds, false, 100 + now))
                {
                    played.Times.Add(now);
                    played.X.Add(ShownX(played.Playback));
                }
            }
            return played;
        }

        [TestCase(20, 0)]
        [TestCase(60, 0)]
        [TestCase(200, 0)]
        [TestCase(60, 4)]
        [TestCase(200, 4)]
        public void APlayerWhoComesNearIsShownInTimeAtOnce(double far, double nearSeconds)
        {
            double arrived = nearSeconds + far;
            Played played = PlayFrom(t => t < nearSeconds || t > arrived ? 0 : 80, arrived + 30);
            Assert.That(played.Behind(arrived + 2.5), Is.InRange(0f, 0.3f));
            Assert.That(played.Behind(arrived + 5), Is.InRange(0f, 0.25f));
            Assert.That(played.Behind(arrived + 29), Is.InRange(0f, 0.25f));
            (float slowest, float fastest) = played.Speeds(arrived + 5);
            Assert.That(slowest, Is.InRange(Speed * 0.75f, Speed * 1.05f));
            Assert.That(fastest, Is.InRange(Speed * 0.95f, Speed * 1.3f));
        }

        [TestCase(1.5)]
        [TestCase(4)]
        [TestCase(20)]
        public void APlayerWhoComesCloserStepByStepIsShownInTime(double metresPerSecond)
        {
            double arrived = 60 + 100 / metresPerSecond;
            Played played = PlayFrom(t => Math.Clamp((arrived - t) * metresPerSecond, 0, 100), arrived + 20);
            Assert.That(played.Behind(arrived + 2.5), Is.InRange(0f, 0.8f));
            Assert.That(played.Behind(arrived + 8), Is.InRange(0f, 0.25f));
        }

        [Test]
        public void AFullBufferIsSkippedNotStretched()
        {
            BasisRemotePosePlayback playback = NewPlayback();
            float shown = 0f;
            int sequence = 0;
            // Five frames for each one the label leaves time for.
            for (double now = 0; now < 20; now += 0.01)
            {
                playback.Enqueue(Frame((byte)sequence++, (float)now * Speed, 100 + now), 100 + now);
                if (playback.Advance(0.01, false, 100 + now))
                {
                    shown = ShownX(playback);
                    Assert.That(playback.Next.ServerTimeSeconds - playback.Current.ServerTimeSeconds, Is.LessThanOrEqualTo(0.6));
                }
            }
            Assert.That(20 - shown / Speed, Is.InRange(0.0, 1.0));
        }

        [TestCase(6)]
        [TestCase(12)]
        [TestCase(20)]
        public void APauseWhileThePaceIsMeasuredIsNotCarriedOn(int after)
        {
            // The label stays, one frame comes 1.6 s after the one before.
            BasisRemotePosePlayback playback = NewPlayback();
            int sequence = 0;
            double next = 0, worst = 0, late = 0;
            for (double now = FrameSeconds; now < 15; now += FrameSeconds)
            {
                if (now >= next)
                {
                    next = now + (sequence == after ? 1.6 : SendSeconds);
                    sequence++;
                    if (sequence % 6 != 0)
                    {
                        playback.Enqueue(Frame((byte)sequence, (float)now * Speed, 100 + now), 100 + now);
                    }
                }
                if (playback.Advance(FrameSeconds, false, 100 + now))
                {
                    double since = now - after * SendSeconds - 1.6, behind = now - ShownX(playback) / Speed;
                    worst = since > 1 ? Math.Max(worst, behind) : worst;
                    late = since > 4 ? Math.Max(late, behind) : late;
                }
            }
            Assert.That(worst, Is.LessThan(0.75));
            Assert.That(late, Is.LessThan(0.3));
        }

        [Test]
        public void RepeatedFramesAddNoDelay()
        {
            float once = Play(20, _ => new[] { Way }).Behind(19), twice = Play(20, i => i % 4 == 0 ? new[] { Way, 0.05 } : new[] { Way }).Behind(19);
            Assert.That(twice, Is.EqualTo(once).Within(0.02f));
        }

        [Test]
        public void ScatteredDelaysNeitherFreezeNorRushTheWalker()
        {
            System.Random random = new System.Random(7);
            Played played = Play(60, _ => new[] { Way + random.NextDouble() * 0.15 });
            Assert.That(played.Playback.Rough, Is.True);
            (float slowest, float fastest) = played.Speeds(20);
            Assert.That(slowest, Is.InRange(Speed * 0.8f, Speed * 1.05f));
            Assert.That(fastest, Is.InRange(Speed * 0.95f, Speed * 1.25f));
        }

        [Test]
        public void AVeryBadLinkIsNotShownLaterThanTheLimit()
        {
            System.Random random = new System.Random(11);
            Played played = Play(60, _ => new[] { Way + random.NextDouble() * 0.4 });
            Assert.That(played.Playback.Rough, Is.True);
            // Holds for frames later than the limit come on top and are made up again, so the middle one of many moments.
            List<float> behind = new List<float>();
            for (double at = 20; at < 59; at += 0.25)
            {
                behind.Add(played.Behind(at));
            }
            behind.Sort();
            Assert.That((double)behind[behind.Count / 2], Is.InRange(0.0, Way + 0.25 + 0.1));
        }

        [Test]
        public void TheDelayGoesBackOnceTheLinkIsGoodAgain()
        {
            System.Random random = new System.Random(3);
            float even = Play(60, _ => new[] { Way }).Behind(58);
            Played played = Play(60, i => new[] { Way + (i < 400 ? random.NextDouble() * 0.25 : 0.0) });
            Assert.That(played.Behind(19), Is.GreaterThan(even + 0.05f), "scattered delays take a longer buffer");
            Assert.That(played.Playback.Rough, Is.False);
            Assert.That(played.Behind(32), Is.EqualTo(even).Within(0.05f));
            Assert.That(played.Behind(58), Is.EqualTo(even).Within(0.05f));
            Assert.That(played.Speeds(20).Fastest, Is.LessThan(Speed * 1.3f));
        }

        [TestCase(0.4)]
        [TestCase(1.7)]
        public void AStandingPlayerIsNotABadLink(double pause)
        {
            // A still player sends nothing: 2 seconds of walking, then a pause, over and over.
            double cycle = 2 + pause;
            Played played = Play(40, _ => new[] { Way }, t => Math.Floor(t / cycle) * 2 + Math.Min(t % cycle, 2), t => t % cycle < 2 + SendSeconds);
            Assert.That(played.Playback.Rough, Is.False);
            Assert.That(played.Playback.JitterDepth, Is.EqualTo((float)BasisNetworkReceiver.MinJitterDepth));
        }

        [Test]
        public void OneStallIsNotCarriedAsDelay()
        {
            // Everything sent within 0.4 s arrives together at its end.
            Played played = Play(40, i => new[] { i >= 200 && i < 208 ? Way + (208 - i) * SendSeconds : Way });
            Assert.That(played.Playback.Rough, Is.False);
            Assert.That(played.Behind(30), Is.EqualTo(played.Behind(9)).Within(0.06f));
        }

        [Test]
        public void ResetForgetsTheStream()
        {
            System.Random random = new System.Random(5);
            BasisRemotePosePlayback playback = Play(20, _ => new[] { Way + random.NextDouble() * 0.2 }).Playback;
            Assert.That(playback.Rough, Is.True);
            playback.Reset();
            Assert.That(playback.Rough, Is.False);
            Assert.That(playback.StagedCount, Is.Zero);
            Assert.That(playback.Current, Is.Null);
            Assert.That(playback.SeenPackets, Is.Zero);
            Assert.That(playback.Advance(FrameSeconds, false, 200), Is.False);
        }

        [Test]
        public void TheSplineKeepsItsPaceBesideALongerWindow()
        {
            // Turning evenly, 0.1 rad a frame, one frame lost: the outer frame is two steps away.
            static quaternion Turn(float angle) => quaternion.AxisAngle(new float3(0f, 1f, 0f), angle);
            static float Angle(quaternion q) => 2f * math.atan2(q.value.y, q.value.w);
            float even = Angle(BasisRemoteInterpolationCore.Rotation(Turn(-0.1f), Turn(0f), Turn(0.1f), Turn(0.2f), 0.25f));
            float beside = Angle(BasisRemoteInterpolationCore.Rotation(Turn(-0.2f), Turn(0f), Turn(0.1f), Turn(0.2f), 0.25f, 2f / 3f, 1f));
            float unweighted = Angle(BasisRemoteInterpolationCore.Rotation(Turn(-0.2f), Turn(0f), Turn(0.1f), Turn(0.2f), 0.25f));
            Assert.That(beside, Is.EqualTo(even).Within(1e-3f));
            Assert.That(math.abs(unweighted - 0.025f), Is.GreaterThan(0.002f));
        }
    }
}
