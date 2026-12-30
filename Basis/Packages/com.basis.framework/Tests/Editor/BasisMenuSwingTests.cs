using Basis.BasisUI;
using NUnit.Framework;
using UnityEngine;

namespace Basis.Tests
{
    public class BasisMenuSwingTests
    {
        private static BasisMenuSwing At(Vector3 point)
        {
            BasisMenuSwing swing = default;
            swing.Take(point);
            return swing;
        }

        [Test]
        public void TakingHoldMovesNothing()
        {
            BasisMenuSwing swing = At(Vector3.forward);
            swing.Pull(Vector3.forward, 0.5f, 1f, 1f / 90f);
            Assert.That(Vector3.Distance(swing.Point, Vector3.forward), Is.LessThan(1e-5f));
        }

        [TestCase(30)]
        [TestCase(90)]
        [TestCase(144)]
        public void TrailsASwingThenRunsOnAndSettles(int rate)
        {
            BasisMenuSwing swing = At(Vector3.zero);
            swing.Pull(Vector3.right * 0.3f, 0.15f, 1f, 1f / rate);
            Assert.That(swing.Point.x, Is.InRange(0f, 0.15f));
            float furthest = 0f;
            for (int frame = 0; frame < rate * 2; frame++)
            {
                swing.Pull(Vector3.right * 0.3f, 0.15f, 1f, 1f / rate);
                furthest = Mathf.Max(furthest, swing.Point.x);
            }
            Assert.That(furthest, Is.InRange(0.301f, 0.33f));
            Assert.That(swing.Point.x, Is.EqualTo(0.3f).Within(0.001f));
        }

        [Test]
        public void WithoutGiveItIsWhereTheHandAims()
        {
            BasisMenuSwing swing = At(Vector3.zero);
            swing.Pull(Vector3.one, 0f, 1f, 1f / 90f);
            Assert.That(swing.Point, Is.EqualTo(Vector3.one));
        }

        [Test]
        public void NeverTrailsFurtherThanItsSlack()
        {
            BasisMenuSwing swing = At(Vector3.zero);
            swing.Pull(Vector3.right * 5f, 1f, 0.2f, 1f / 90f);
            Assert.That(Vector3.Distance(swing.Point, Vector3.right * 5f), Is.LessThan(0.2001f));
        }

        [Test]
        public void GlidesNoFurtherThanItsReach()
        {
            BasisMenuSwing swing = At(Vector3.zero);
            for (int frame = 0; frame < 10; frame++)
            {
                swing.Pull(Vector3.right * frame, 0.15f, 1f, 1f / 90f);
            }
            float from = swing.Point.x;
            swing.Release(0.25f);
            int frames = 0;
            while (swing.Glide(1f / 90f) && frames < 900)
            {
                frames++;
            }
            Assert.That(frames, Is.LessThan(180));
            Assert.That(swing.Point.x - from, Is.InRange(0f, 0.2501f));
        }

        [Test]
        public void TheLineLeavesAlongTheAim()
        {
            Vector3 bend = BasisMenuSwing.Bend(Vector3.zero, Vector3.forward, new Vector3(0.6f, 0f, 0.8f));
            Vector3 middle = new Vector3(0.3f, 0f, 0.4f) + bend;
            Assert.That(Vector3.Angle(middle, Vector3.forward), Is.LessThan(0.01f));
            Assert.That(BasisMenuSwing.Bend(Vector3.zero, Vector3.forward, Vector3.forward).magnitude, Is.LessThan(1e-6f));
        }
    }
}
