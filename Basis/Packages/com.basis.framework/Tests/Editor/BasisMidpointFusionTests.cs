using Basis.BasisUI;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.Device_Management.Devices.Pairing;
using NUnit.Framework;
using UnityEngine;

namespace Basis.Tests.Devices
{
    public class BasisVirtualMidpointInputTests
    {
        private class Partner : BasisInput
        {
            public Vector3 Position;
            public float Lift;
            public int Polls;

            public override void LateDoPollData()
            {
                Polls++;
                PoseVerticalLift = Lift;
                UnscaledDeviceCoord.position = Position + Vector3.up * Lift;
                UnscaledDeviceCoord.rotation = Quaternion.identity;
            }

            public override void ShowTrackedVisual() { }
            public override void PlayHaptic(float duration, float amplitude, float frequency) { }
            public override void PlaySoundEffect(string soundEffectName, float volume) { }
        }

        private Partner _a, _b;
        private BasisVirtualMidpointInput _pair;

        [SetUp]
        public void SetUp()
        {
            var go = new GameObject("midpoint test");
            go.SetActive(false);
            _pair = go.AddComponent<BasisVirtualMidpointInput>();
            _pair.PartnerA = _a = go.AddComponent<Partner>();
            _pair.PartnerB = _b = go.AddComponent<Partner>();
            _a.Position = new Vector3(-0.1f, 1f, 0f);
            _b.Position = new Vector3(0.1f, 1f, 0f);
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_pair.gameObject);

        [Test]
        public void CalibrationPollRefreshesLinkedPartnersAndAppliesLiftToAStationaryPair()
        {
            _pair.PollCalibrationPose();
            Assert.That(_a.Polls, Is.EqualTo(1));
            Assert.That(_b.Polls, Is.EqualTo(1));
            Assert.That(_pair.UnscaledDeviceCoord.position, Is.EqualTo(Vector3.up));

            for (int frame = 1; frame <= 90; frame++) _pair.PollMidpoint(frame, 1f / 90f);
            Assert.That(_pair.HasUsableCalibrationPose, Is.True);
            Assert.That(_a.Polls, Is.EqualTo(1));
            Assert.That(_b.Polls, Is.EqualTo(1));

            _a.Lift = _b.Lift = -1f;
            _pair.PollCalibrationPose();
            Assert.That(_pair.UnscaledDeviceCoord.position, Is.EqualTo(Vector3.zero));
            Assert.That(_pair.HasUsableCalibrationPose, Is.True);
        }

        [Test]
        public void PairRequiresBothPartnersToPrimeAndOnlyOneToStayTracked()
        {
            _b.PoseLost = true;
            _pair.PollCalibrationPose();
            Assert.That(_pair.HasUsableCalibrationPose, Is.False);
            _b.PoseLost = false;
            _pair.PollCalibrationPose();
            Assert.That(_pair.HasUsableCalibrationPose, Is.True);
            _pair.PartnerA = null;
            _pair.PollCalibrationPose();
            Assert.That(_pair.HasUsableCalibrationPose, Is.True);
            _b.PoseLost = true;
            _pair.PollCalibrationPose();
            Assert.That(_pair.HasUsableCalibrationPose, Is.False);
            _b.PoseLost = false;
            _pair.PollCalibrationPose();
            Assert.That(_pair.HasUsableCalibrationPose, Is.True);
        }

        [Test]
        public void RepeatedPollsInOneFrameDoNotAdvanceFusionFilters()
        {
            _pair.PollCalibrationPose();
            _a.PoseLost = _b.PoseLost = true;
            _pair.PollMidpoint(0, 1f / 90f);
            _a.PoseLost = _b.PoseLost = false;
            _a.UnscaledDeviceCoord.position += Vector3.forward * 0.2f;
            _b.UnscaledDeviceCoord.position += Vector3.forward * 0.2f;
            _pair.PollMidpoint(1, 1f / 90f);
            Vector3 first = _pair.UnscaledDeviceCoord.position;
            for (int i = 0; i < 30; i++) _pair.PollMidpoint(1, 1f / 90f);
            Assert.That(_pair.UnscaledDeviceCoord.position, Is.EqualTo(first));
            _pair.PollMidpoint(2, 1f / 90f);
            Assert.That(_pair.UnscaledDeviceCoord.position.z, Is.GreaterThan(first.z));
        }
    }

    public class BasisMidpointFusionTests
    {
        private static readonly BasisMidpointFusionTunables Defaults = BasisMidpointFusionTunables.Default();
        private static readonly Quaternion Zero = new Quaternion(0f, 0f, 0f, 0f);

        private struct Result
        {
            public Vector3 Mid;
            public Quaternion Rot;
            public float WA;
            public float WB;
            public float T;
        }

        private static Quaternion Yaw(float degrees)
        {
            return Quaternion.AngleAxis(degrees, Vector3.up);
        }

        private static float Angle(Quaternion a, Quaternion b)
        {
            Quaternion na = Normalized(a);
            Quaternion nb = Normalized(b);
            float dot = Mathf.Abs(na.x * nb.x + na.y * nb.y + na.z * nb.z + na.w * nb.w);
            return 2f * Mathf.Acos(Mathf.Min(1f, dot)) * Mathf.Rad2Deg;
        }

        private static Quaternion Normalized(Quaternion q)
        {
            float length = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            return new Quaternion(q.x / length, q.y / length, q.z / length, q.w / length);
        }

        private static Result Step(ref BasisMidpointFusionState s, Vector3 a, Vector3 b, Quaternion ra, Quaternion rb)
        {
            return Step(ref s, a, b, ra, rb, Defaults, 1f / 90f, false, false);
        }

        private static Result Step(ref BasisMidpointFusionState s, Vector3 a, Vector3 b, Quaternion ra, Quaternion rb, BasisMidpointFusionTunables t, float dt = 1f / 90f, bool aLost = false, bool bLost = false)
        {
            BasisMidpointFusionCore.Step(ref s, a, b, ra, rb, aLost, bLost, t, dt, out Vector3 mid, out Quaternion rot, out float wa, out float wb, out float blend);
            return new Result { Mid = mid, Rot = rot, WA = wa, WB = wb, T = blend };
        }

        [Test]
        public void TheFirstFramePrimesTheRestDistanceAndHalfOffset()
        {
            BasisMidpointFusionState s = BasisMidpointFusionState.Fresh();
            Result r = Step(ref s, new Vector3(0.1f, 1f, 0f), new Vector3(-0.1f, 1f, 0f), Yaw(0f), Yaw(90f));
            Assert.That(Vector3.Distance(r.Mid, new Vector3(0f, 1f, 0f)), Is.LessThan(1e-6f));
            Assert.That(s.HasLastPositions, Is.True);
            Assert.That(s.ExpectedDistance, Is.EqualTo(0.2f).Within(1e-5f));
            Assert.That(Angle(s.HalfRestOffset, Yaw(45f)), Is.LessThan(0.01f));
            Assert.That(Angle(r.Rot, Yaw(45f)), Is.LessThan(0.01f));
        }

        [Test]
        public void APrimeWaitsForBothPartnersToHaveAPose()
        {
            BasisMidpointFusionState s = BasisMidpointFusionState.Fresh();
            Step(ref s, Vector3.right, Vector3.left, Quaternion.identity, Zero);
            Assert.That(s.HasLastPositions, Is.False);
            Assert.That(s.HalfRestOffset, Is.EqualTo(Quaternion.identity));
            Step(ref s, Vector3.right, Vector3.left, Quaternion.identity, Quaternion.identity);
            Assert.That(s.HasLastPositions, Is.True);
        }

        [Test]
        public void ARigidPairMovingTogetherFusesToItsCentreAndItsOwnRotation()
        {
            BasisMidpointFusionState s = BasisMidpointFusionState.Fresh();
            Vector3 offsetA = new Vector3(0.08f, 0f, 0f);
            Vector3 offsetB = new Vector3(-0.08f, 0f, 0.02f);
            Quaternion mountA = Yaw(30f);
            Quaternion mountB = Yaw(-50f);
            for (int frame = 0; frame < 180; frame++)
            {
                float time = frame / 90f;
                Quaternion body = Yaw(40f * Mathf.Sin(time * 2f));
                Vector3 centre = new Vector3(0.3f * Mathf.Sin(time), 0.95f + 0.05f * Mathf.Cos(time * 3f), 0.2f * time);
                Vector3 a = centre + body * offsetA;
                Vector3 b = centre + body * offsetB;
                Result r = Step(ref s, a, b, body * mountA, body * mountB);
                Assert.That(Vector3.Distance(r.Mid, (a + b) * 0.5f), Is.LessThan(0.002f), $"frame {frame}");
                Quaternion expected = body * mountA * Quaternion.Slerp(Quaternion.identity, Quaternion.Inverse(mountA) * mountB, 0.5f);
                Assert.That(Angle(r.Rot, expected), Is.LessThan(0.05f), $"frame {frame}");
            }
            Quaternion atA = BasisMidpointRotationFusion.ProjectAndSlerp(mountA, mountB, 0f, s.HalfRestOffset);
            Quaternion atB = BasisMidpointRotationFusion.ProjectAndSlerp(mountA, mountB, 1f, s.HalfRestOffset);
            Assert.That(Angle(atA, atB), Is.LessThan(0.01f));
        }

        [Test]
        public void AGlitchingHalfLosesWeightSoTheMidpointBarelyMoves()
        {
            BasisMidpointFusionState s = BasisMidpointFusionState.Fresh();
            Vector3 a = new Vector3(0.1f, 1f, 0f);
            Vector3 b = new Vector3(-0.1f, 1f, 0f);
            for (int frame = 0; frame < 60; frame++)
            {
                float wobble = 0.001f * Mathf.Sin(frame * 0.5f);
                Step(ref s, a + new Vector3(0f, wobble, 0f), b + new Vector3(0f, wobble, 0f), Quaternion.identity, Quaternion.identity);
            }
            Vector3 before = Step(ref s, a, b, Quaternion.identity, Quaternion.identity).Mid;
            Result r = default;
            Vector3 glitched = a;
            for (int frame = 0; frame < 8; frame++)
            {
                glitched = a + new Vector3(0f, 0f, frame % 2 == 0 ? 0.15f : -0.15f);
                r = Step(ref s, glitched, b, Quaternion.identity, Quaternion.identity);
            }
            Assert.That(r.WA, Is.LessThan(0.15f));
            Assert.That(r.WB, Is.GreaterThan(0.9f));
            float naive = Mathf.Abs(((glitched + b) * 0.5f - before).z);
            float moved = Mathf.Abs((r.Mid - before).z);
            Assert.That(moved, Is.LessThan(naive * 0.3f));
            Assert.That(s.EmaVelA, Is.LessThan(0.01f));
        }

        private static readonly Vector3 GapHalfA = new Vector3(0.09f, 1f, 0f);
        private static readonly Vector3 GapHalfB = new Vector3(-0.09f, 1f, 0f);

        private static Vector3 Noise(System.Random random, float size)
        {
            return new Vector3((float)random.NextDouble() * 2f - 1f, (float)random.NextDouble() * 2f - 1f, (float)random.NextDouble() * 2f - 1f) * size;
        }

        private static Result StillFrames(ref BasisMidpointFusionState s, Vector3 a, Vector3 b, System.Random random, int frames, float fps)
        {
            Result r = default;
            for (int frame = 0; frame < frames; frame++)
            {
                r = Step(ref s, a + Noise(random, 0.0003f), b + Noise(random, 0.0003f), Quaternion.identity, Quaternion.identity, Defaults, 1f / fps);
            }
            return r;
        }

        [TestCase(90f)]
        [TestCase(45f)]
        public void WhenOneHalfLosesTrustTheMiddleStaysWhereItWas(float fps)
        {
            System.Random random = new System.Random(1);
            BasisMidpointFusionState s = BasisMidpointFusionState.Fresh();
            Result r = StillFrames(ref s, GapHalfA, GapHalfB, random, 60, fps);
            Vector3 centre = (GapHalfA + GapHalfB) * 0.5f;
            Vector3 last = r.Mid;
            float lowest = 1f;
            for (int frame = 0; frame < 60; frame++)
            {
                // Jumps of 15 cm to and fro. The plain blend would slide 9 cm onto the other half.
                Vector3 glitched = GapHalfB + new Vector3(0f, 0f, frame % 2 == 0 ? 0.15f : -0.15f);
                r = Step(ref s, GapHalfA + Noise(random, 0.0003f), glitched, Quaternion.identity, Quaternion.identity, Defaults, 1f / fps);
                lowest = Mathf.Min(lowest, r.T);
                if (frame > 20)
                {
                    Assert.That(Vector3.Distance(r.Mid, centre), Is.LessThan(0.012f), $"frame {frame}");
                }
            }
            Assert.That(lowest, Is.LessThan(0.05f));
            last = r.Mid;
            for (int frame = 0; frame < 60; frame++)
            {
                r = StillFrames(ref s, GapHalfA, GapHalfB, random, 1, fps);
                Assert.That(Vector3.Distance(r.Mid, last), Is.LessThan(0.012f), $"back, frame {frame}");
                last = r.Mid;
            }
            Assert.That(Vector3.Distance(r.Mid, centre), Is.LessThan(0.001f));
        }

        [Test]
        public void TheMiddleTurnsWithTheTrustedHalf()
        {
            System.Random random = new System.Random(2);
            BasisMidpointFusionState s = BasisMidpointFusionState.Fresh();
            StillFrames(ref s, GapHalfA, GapHalfB, random, 60, 90f);
            Vector3 centre = (GapHalfA + GapHalfB) * 0.5f;
            Result r = default;
            for (int frame = 1; frame <= 45; frame++)
            {
                Quaternion body = Yaw(frame * 2f);
                Vector3 a = centre + body * (GapHalfA - centre) + Noise(random, 0.0003f);
                Vector3 glitched = centre + body * (GapHalfB - centre) + new Vector3(0f, frame % 2 == 0 ? 0.3f : -0.3f, 0f);
                r = Step(ref s, a, glitched, body, body);
            }
            Assert.That(r.T, Is.LessThan(0.05f));
            Assert.That(Vector3.Distance(r.Mid, centre), Is.LessThan(0.02f));
        }

        [Test]
        public void EqualTrustGivesThePlainMiddleWhateverWasLearned()
        {
            BasisMidpointFusionState s = BasisMidpointFusionState.Fresh();
            Step(ref s, GapHalfA, GapHalfB, Quaternion.identity, Quaternion.identity);
            s.GapA = new Vector3(5f, 5f, 5f);
            s.GapB = new Vector3(-7f, 0f, 3f);
            Result r = Step(ref s, GapHalfA, GapHalfB, Quaternion.identity, Quaternion.identity);
            Assert.That(r.T, Is.EqualTo(0.5f));
            Assert.That(Vector3.Distance(r.Mid, (GapHalfA + GapHalfB) * 0.5f), Is.LessThan(1e-6f));
        }

        [Test]
        public void AfterARealSlipTheNewPlaceIsTheOneThatIsKept()
        {
            System.Random random = new System.Random(3);
            BasisMidpointFusionState s = BasisMidpointFusionState.Fresh();
            StillFrames(ref s, GapHalfA, GapHalfB, random, 60, 90f);
            // Further than the lockstep allows, so the distance itself is not learned again.
            Vector3 slipped = GapHalfB + new Vector3(-0.1f, 0f, 0f);
            Result settled = StillFrames(ref s, GapHalfA, slipped, random, 450, 90f);
            Assert.That(Vector3.Distance(settled.Mid, (GapHalfA + slipped) * 0.5f), Is.LessThan(0.001f));
            Result r = default;
            for (int frame = 0; frame < 45; frame++)
            {
                r = Step(ref s, GapHalfA + Noise(random, 0.0003f), slipped + new Vector3(0f, 0f, frame % 2 == 0 ? 0.15f : -0.15f), Quaternion.identity, Quaternion.identity);
            }
            Assert.That(r.T, Is.LessThan(0.05f));
            Assert.That(Vector3.Distance(r.Mid, settled.Mid), Is.LessThan(0.012f));
        }

        [Test]
        public void ALossBeforeAnythingWasLearnedKeepsTheFirstMiddle()
        {
            System.Random random = new System.Random(4);
            BasisMidpointFusionState s = BasisMidpointFusionState.Fresh();
            Vector3 centre = Step(ref s, GapHalfA, GapHalfB, Quaternion.identity, Quaternion.identity).Mid;
            Result r = default;
            for (int frame = 0; frame < 30; frame++)
            {
                r = Step(ref s, GapHalfA + Noise(random, 0.0003f), GapHalfB + new Vector3(0f, 0f, frame % 2 == 0 ? 0.15f : -0.15f), Quaternion.identity, Quaternion.identity);
            }
            Assert.That(r.T, Is.LessThan(0.05f));
            Assert.That(Vector3.Distance(r.Mid, centre), Is.LessThan(0.012f));
        }

        [Test]
        public void ADroppedPartnerIsFollowedFromWhereItWasWithoutAJump()
        {
            BasisMidpointFusionState s = BasisMidpointFusionState.Fresh();
            Vector3 a = new Vector3(0.1f, 1f, 0f);
            Vector3 b = new Vector3(-0.1f, 1f, 0f);
            Step(ref s, a, b, Quaternion.identity, Yaw(20f));
            Result last = Step(ref s, a, b, Quaternion.identity, Yaw(20f));
            Result r = Step(ref s, a, Vector3.zero, Quaternion.identity, Zero);
            Assert.That(Vector3.Distance(r.Mid, last.Mid), Is.LessThan(1e-5f));
            Assert.That(r.T, Is.EqualTo(0f));
            Result moved = Step(ref s, a + new Vector3(0f, 0f, 0.05f), Vector3.zero, Quaternion.identity, Zero);
            Assert.That(Vector3.Distance(moved.Mid, last.Mid + new Vector3(0f, 0f, 0.05f)), Is.LessThan(1e-5f));
            Assert.That(Angle(moved.Rot, s.HalfRestOffset), Is.LessThan(0.01f));
        }

        [Test]
        public void AWhollyDarkPairHoldsItsLastPose()
        {
            BasisMidpointFusionState s = BasisMidpointFusionState.Fresh();
            Step(ref s, new Vector3(0.1f, 1f, 0f), new Vector3(-0.1f, 1f, 0f), Yaw(10f), Yaw(10f));
            Result held = Step(ref s, new Vector3(0.1f, 1.1f, 0f), new Vector3(-0.1f, 1.1f, 0f), Yaw(30f), Yaw(30f));
            Result dark = Step(ref s, Vector3.zero, Vector3.zero, Zero, Zero);
            Assert.That(dark.Mid, Is.EqualTo(held.Mid));
            Assert.That(Angle(held.Rot, dark.Rot), Is.LessThan(1e-3f));
        }

        [Test]
        public void TheRotationLowPassLagsByItsHalfLifeAndIsOffByDefault()
        {
            BasisMidpointFusionState off = BasisMidpointFusionState.Fresh();
            Step(ref off, Vector3.right, Vector3.left, Quaternion.identity, Quaternion.identity);
            Assert.That(Angle(Step(ref off, Vector3.right, Vector3.left, Yaw(90f), Yaw(90f)).Rot, Yaw(90f)), Is.LessThan(0.01f));

            BasisMidpointFusionTunables tunables = Defaults;
            tunables.RotationHalfLife = 0.1f;
            BasisMidpointFusionState on = BasisMidpointFusionState.Fresh();
            Step(ref on, Vector3.right, Vector3.left, Quaternion.identity, Quaternion.identity, tunables);
            Result r = Step(ref on, Vector3.right, Vector3.left, Yaw(90f), Yaw(90f), tunables, 0.1f);
            Assert.That(Angle(r.Rot, Yaw(45f)), Is.LessThan(0.05f));
        }

        [Test]
        public void TheRestDistanceTracksSlowFlexButNotADivergence()
        {
            BasisMidpointFusionTunables t = Defaults;
            t.FrozenSeconds = 0f;
            BasisMidpointFusionState s = BasisMidpointFusionState.Fresh();
            Step(ref s, new Vector3(0.1f, 1f, 0f), new Vector3(-0.1f, 1f, 0f), Quaternion.identity, Quaternion.identity, t);
            for (int i = 0; i < 400; i++)
            {
                Step(ref s, new Vector3(0.105f, 1f, 0f), new Vector3(-0.105f, 1f, 0f), Quaternion.identity, Quaternion.identity, t);
            }
            Assert.That(s.ExpectedDistance, Is.EqualTo(0.21f).Within(0.001f));
            for (int i = 0; i < 400; i++)
            {
                Step(ref s, new Vector3(0.205f, 1f, 0f), new Vector3(-0.205f, 1f, 0f), Quaternion.identity, Quaternion.identity, t);
            }
            Assert.That(s.ExpectedDistance, Is.EqualTo(0.21f).Within(0.01f));
        }

        [Test]
        public void ZeroAndNonFiniteQuaternionsAreUnusable()
        {
            Assert.That(BasisMidpointRotationFusion.IsUsable(Zero), Is.False);
            Assert.That(BasisMidpointRotationFusion.IsUsable(new Quaternion(float.NaN, 0f, 0f, 1f)), Is.False);
            Assert.That(BasisMidpointRotationFusion.IsUsable(new Quaternion(float.PositiveInfinity, 0f, 0f, 1f)), Is.False);
            Assert.That(BasisMidpointRotationFusion.IsUsable(Yaw(10f)), Is.True);
            Assert.That(BasisMidpointRotationFusion.ComputeHalfRestOffset(Zero, Yaw(10f)), Is.EqualTo(Quaternion.identity));
            Assert.That(BasisMidpointRotationFusion.ProjectAndSlerp(Zero, Zero, 0.5f, Yaw(10f)), Is.EqualTo(Quaternion.identity));
        }

        [Test]
        public void ALostHalfDropsOutLikeADarkOne()
        {
            BasisMidpointFusionState s = BasisMidpointFusionState.Fresh();
            Vector3 a = new Vector3(0.1f, 1f, 0f);
            Vector3 b = new Vector3(-0.1f, 1f, 0f);
            Step(ref s, a, b, Quaternion.identity, Quaternion.identity);
            Result last = Step(ref s, a + new Vector3(0f, 0.001f, 0f), b, Quaternion.identity, Quaternion.identity);
            Result r = Step(ref s, a + new Vector3(0f, 0.002f, 0f), b + new Vector3(0f, 0f, 0.5f), Quaternion.identity, Quaternion.identity, Defaults, 1f / 90f, false, true);
            Assert.That(r.T, Is.EqualTo(0f));
            Assert.That(Vector3.Distance(r.Mid, last.Mid), Is.LessThan(0.0015f));
            Assert.That(s.WasUsableB, Is.False);
        }

        [Test]
        public void AHalfWhosePoseRepeatsExactlyIsTreatedAsLost()
        {
            Vector3 a = new Vector3(0.1f, 1f, 0f);
            Vector3 b = new Vector3(-0.1f, 1f, 0f);
            int frames = Mathf.CeilToInt(Defaults.FrozenSeconds * 90f) + 2;
            BasisMidpointFusionState s = BasisMidpointFusionState.Fresh();
            for (int frame = 0; frame < frames; frame++)
            {
                Step(ref s, a + new Vector3(0f, 0.0005f * frame, 0f), b, Quaternion.identity, Quaternion.identity);
            }
            Assert.That(s.WasUsableA, Is.True);
            Assert.That(s.WasUsableB, Is.False);

            BasisMidpointFusionTunables t = Defaults;
            t.FrozenSeconds = 0f;
            BasisMidpointFusionState kept = BasisMidpointFusionState.Fresh();
            for (int frame = 0; frame < frames; frame++)
            {
                Step(ref kept, a + new Vector3(0f, 0.0005f * frame, 0f), b, Quaternion.identity, Quaternion.identity, t);
            }
            Assert.That(kept.WasUsableB, Is.True);
        }

        [Test]
        public void ADroppedHalfIsFollowedRigidlyThroughTheLiveHalfsTurn()
        {
            BasisMidpointFusionState s = BasisMidpointFusionState.Fresh();
            Vector3 a = new Vector3(0.1f, 1f, 0f);
            Vector3 b = new Vector3(-0.1f, 1f, 0f);
            Step(ref s, a, b, Quaternion.identity, Quaternion.identity);
            Result last = Step(ref s, a + new Vector3(0f, 0.001f, 0f), b, Quaternion.identity, Quaternion.identity);
            Vector3 pivot = a + new Vector3(0f, 0.001f, 0f);
            Step(ref s, pivot, Vector3.zero, Quaternion.identity, Zero);
            Result r = default;
            for (int frame = 1; frame <= 90; frame++)
            {
                r = Step(ref s, pivot, Vector3.zero, Yaw(frame), Zero);
            }
            Vector3 expected = pivot + Yaw(90f) * (last.Mid - pivot);
            Assert.That(Vector3.Distance(r.Mid, expected), Is.LessThan(0.002f));
            Assert.That(Angle(r.Rot, Yaw(90f) * last.Rot), Is.LessThan(0.5f));
        }

        [Test]
        public void AReturningHalfFadesInInsteadOfSnapping()
        {
            BasisMidpointFusionState s = BasisMidpointFusionState.Fresh();
            Vector3 a = new Vector3(0.1f, 1f, 0f);
            Vector3 b = new Vector3(-0.1f, 1f, 0f);
            Step(ref s, a, b, Quaternion.identity, Quaternion.identity);
            Step(ref s, a + new Vector3(0f, 0.001f, 0f), b + new Vector3(0f, 0.001f, 0f), Quaternion.identity, Quaternion.identity);
            Result dark = Step(ref s, a, Vector3.zero, Quaternion.identity, Zero);
            Vector3 back = b + new Vector3(0f, 0f, 0.06f);
            Result first = Step(ref s, a + new Vector3(0f, 0.0005f, 0f), back, Quaternion.identity, Quaternion.identity);
            Assert.That(Vector3.Distance(first.Mid, dark.Mid), Is.LessThan(0.002f));
            Result r = first;
            for (int frame = 0; frame < 90; frame++)
            {
                float wobble = 0.0005f * (frame % 2);
                r = Step(ref s, a + new Vector3(0f, wobble, 0f), back + new Vector3(0f, wobble, 0f), Quaternion.identity, Quaternion.identity);
            }
            Assert.That(s.PosOffset.magnitude, Is.LessThan(1e-4f));
            Assert.That(r.Mid.z, Is.GreaterThan(0.02f));
        }

        [Test]
        public void PerFrameRatesHoldAcrossFrameRates()
        {
            Assert.That(BasisMidpointFusionCore.PerFrameToRate(0.25f, 1f / 90f), Is.EqualTo(0.25f).Within(1e-5f));
            Assert.That(BasisMidpointFusionCore.PerFrameToRate(1f, 1f / 30f), Is.EqualTo(1f));
            float half = BasisMidpointFusionCore.PerFrameToRate(0.25f, 1f / 180f);
            Assert.That(1f - (1f - half) * (1f - half), Is.EqualTo(0.25f).Within(1e-5f));
        }

        [Test]
        public void DefaultsMatchTheSettingsDefaults()
        {
            Assert.That(Defaults.SurprisePenalty, Is.EqualTo(BasisSettingsDefaults.PairingSurprisePenalty.DefaultValue.GetDefault()));
            Assert.That(Defaults.SurpriseClamp, Is.EqualTo(BasisSettingsDefaults.PairingSurpriseClamp.DefaultValue.GetDefault()));
            Assert.That(Defaults.EmaFloor, Is.EqualTo(BasisSettingsDefaults.PairingEmaFloor.DefaultValue.GetDefault()));
            Assert.That(Defaults.MaxCorrectionStrength, Is.EqualTo(BasisSettingsDefaults.PairingMaxCorrectionStrength.DefaultValue.GetDefault()));
            Assert.That(Defaults.SoftSnapHalfLife, Is.EqualTo(BasisSettingsDefaults.PairingSoftSnapHalfLife.DefaultValue.GetDefault()));
            Assert.That(Defaults.LockstepTolerance, Is.EqualTo(BasisSettingsDefaults.PairingLockstepTolerance.DefaultValue.GetDefault()));
            Assert.That(Defaults.EmaAlpha, Is.EqualTo(BasisSettingsDefaults.PairingEmaAlpha.DefaultValue.GetDefault()));
            Assert.That(Defaults.DistanceEmaAlpha, Is.EqualTo(BasisSettingsDefaults.PairingDistanceEmaAlpha.DefaultValue.GetDefault()));
            Assert.That(Defaults.WeightSmoothing, Is.EqualTo(BasisSettingsDefaults.PairingWeightSmoothing.DefaultValue.GetDefault()));
            Assert.That(Defaults.RotationHalfLife, Is.EqualTo(0f));
            Assert.That(BasisSettingsDefaults.PairingRotationHalfLife.DefaultValue.GetDefault(), Is.EqualTo(0f));
        }
    }
}
