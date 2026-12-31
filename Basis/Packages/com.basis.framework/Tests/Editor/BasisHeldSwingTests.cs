using Basis.Scripts.BasisSdk.Interactions;
using NUnit.Framework;
using UnityEngine;

namespace Basis.Tests
{
    public class BasisHeldSwingTests
    {
        private static readonly Vector3 Hand = new Vector3(0.2f, 1.2f, 0f);

        private static Vector3 Turned(float degrees) => new Vector3(Mathf.Sin(degrees * Mathf.Deg2Rad), 0f, Mathf.Cos(degrees * Mathf.Deg2Rad));

        /// <summary>The hand turns 25 degrees in a sixth of a second and stops.</summary>
        private static Vector3 AimAt(float time) => Hand + Turned(25f * Mathf.Clamp01(time * 6f)) * 2f;

        private static Vector3[] Swung(int rate, float give, float seconds)
        {
            BasisHeldSwing swing = default;
            swing.Follow(Hand, AimAt(0f), give, 1f, 1f / rate);
            Vector3[] lags = new Vector3[(int)(rate * seconds)];
            for (int frame = 0; frame < lags.Length; frame++)
            {
                lags[frame] = swing.Follow(Hand, AimAt((frame + 1) / (float)rate), give, 1f, 1f / rate);
            }
            return lags;
        }

        [TestCase(0.15f)]
        [TestCase(0.5f)]
        [TestCase(1f)]
        public void ItTrailsASwingAndSettlesWhereTheHandPutsIt(float give)
        {
            Vector3[] lags = Swung(90, give, 4f);
            Assert.That(lags[14].x, Is.InRange(-0.35f * 1.7f, -0.02f));
            Assert.That(lags[lags.Length - 1].magnitude, Is.LessThan(1e-4f));
            // It runs on past the aim a little, once.
            float past = 0f;
            foreach (Vector3 lag in lags)
            {
                past = Mathf.Max(past, lag.x);
                Assert.That(lag.magnitude, Is.LessThanOrEqualTo(0.35f * 1.7f + 1e-4f));
            }
            Assert.That(past, Is.LessThan(0.06f));
        }

        [TestCase(30)]
        [TestCase(72)]
        [TestCase(144)]
        public void EveryFrameRateSwingsTheSameWay(int rate)
        {
            Vector3[] fine = Swung(720, 0.5f, 1f);
            Vector3[] lags = Swung(rate, 0.5f, 1f);
            for (int frame = 0; frame < lags.Length; frame++)
            {
                Assert.That(Vector3.Distance(lags[frame], fine[(frame + 1) * 720 / rate - 1]), Is.LessThan(0.01f), $"frame {frame}");
            }
        }

        [Test]
        public void ASnapTurnATeleportAndMotionTurnedOffAreNoSwing()
        {
            BasisHeldSwing swing = default;
            swing.Follow(Hand, Hand + Turned(0f) * 2f, 0.5f, 1f, 1f / 72f);
            Assert.That(swing.Follow(Hand, Hand + Turned(45f) * 2f, 0.5f, 1f, 1f / 72f), Is.EqualTo(Vector3.zero));
            Vector3 far = Hand + new Vector3(5f, 0f, 0f);
            Assert.That(swing.Follow(far, far + Turned(45f) * 2f, 0.5f, 1f, 1f / 72f), Is.EqualTo(Vector3.zero));
            Assert.That(swing.Follow(far, far + Turned(50f) * 2f, 0f, 1f, 1f / 72f), Is.EqualTo(Vector3.zero));
            // It is rigid at the hand.
            swing.Stop();
            swing.Follow(Hand, Hand + Turned(0f) * 0.3f, 0.5f, 1f, 1f / 72f);
            Assert.That(swing.Follow(Hand, Hand + Turned(20f) * 0.3f, 0.5f, 1f, 1f / 72f), Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void AHoldThatIsLeftStartsFromRest()
        {
            BasisHeldSwing swing = default;
            swing.Follow(Hand, AimAt(0f), 0.5f, 1f, 1f / 72f);
            Assert.That(swing.Follow(Hand, AimAt(0.05f), 0.5f, 1f, 1f / 72f).magnitude, Is.GreaterThan(0.01f));
            swing.Stop();
            Assert.That(swing.Follow(Hand, AimAt(0.1f), 0.5f, 1f, 1f / 72f), Is.EqualTo(Vector3.zero));
        }

        [TestCase(30, 1f)]
        [TestCase(144, 1f)]
        [TestCase(72, 0.5f)]
        [TestCase(72, 10f)]
        public void TheStickMovesItAtTheSpeedOfTheAvatarsSizeWithinItsLimits(int rate, float size)
        {
            float distance = 2f * size;
            for (int frame = 0; frame < rate; frame++)
            {
                distance = BasisHeldSwing.Push(distance, 1f, 0.2f, 0.2f, 4f, size, 1f / rate);
            }
            Assert.That(distance, Is.EqualTo(2.75f * size).Within(1e-3f * size));
            for (int frame = 0; frame < rate * 10; frame++)
            {
                distance = BasisHeldSwing.Push(distance, 1f, 0.2f, 0.2f, 4f, size, 1f / rate);
            }
            Assert.That(distance, Is.EqualTo(4f * size).Within(1e-3f * size));
            for (int frame = 0; frame < rate * 10; frame++)
            {
                distance = BasisHeldSwing.Push(distance, -1f, 0.2f, 0.2f, 4f, size, 1f / rate);
            }
            Assert.That(distance, Is.EqualTo(0.2f * size).Within(1e-3f * size));
            Assert.That(BasisHeldSwing.IsAway(distance, size, true), Is.False);
            // Taken further out than its limit, it is not pulled in by itself, and comes back when asked to.
            Assert.That(BasisHeldSwing.Push(6f, 1f, 0.2f, 0.2f, 4f, 1f, 0.1f), Is.EqualTo(6f));
            Assert.That(BasisHeldSwing.Push(6f, -1f, 0.2f, 0.2f, 4f, 1f, 0.1f), Is.LessThan(6f));
        }

        [Test]
        public void TheBeamDoesNotFlickerAtTheHand()
        {
            Assert.That(BasisHeldSwing.IsAway(0.32f, 1f, false), Is.False);
            Assert.That(BasisHeldSwing.IsAway(0.34f, 1f, false), Is.True);
            Assert.That(BasisHeldSwing.IsAway(0.31f, 1f, true), Is.True);
            Assert.That(BasisHeldSwing.IsAway(0.29f, 1f, true), Is.False);
            Assert.That(BasisHeldSwing.IsAway(0.62f, 2f, false), Is.False);
        }

        [Test]
        public void AShortBeamFromElsewhereDoesNotSwing()
        {
            BasisHeldSwing swing = default;
            swing.Follow(Hand, Hand + Turned(0f), 0.5f, 1f, 1f / 72f, 0.3f);
            Assert.That(swing.Follow(Hand, Hand + Turned(20f), 0.5f, 1f, 1f / 72f, 0.3f), Is.EqualTo(Vector3.zero));
        }
    }
}
