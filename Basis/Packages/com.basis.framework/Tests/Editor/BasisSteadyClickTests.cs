using System;
using Basis.Scripts.UI;
using NUnit.Framework;
using UnityEngine;

namespace Basis.Framework.Tests
{
    public sealed class BasisSteadyClickTests
    {
        private const float Frame = 1f / 90f;

        /// <summary>A hand that aims at (0, 0): its ray wanders with <see cref="Next"/>'s arguments, the pointer follows the rule.</summary>
        private sealed class Hand
        {
            public readonly BasisSteadyClick Click = new BasisSteadyClick();
            public float PointerX, PointerY;
            private float _restX, _restY;

            public BasisSteadyClick.Step Next(float trigger, float rayX, float rayY = 0f, bool steady = true, bool fine = false)
            {
                var step = Click.Next(trigger, 0.5f, 0.4f, rayX - _restX, rayY - _restY, Frame, steady, fine);
                if (step == BasisSteadyClick.Step.Follow)
                {
                    _restX = PointerX = rayX;
                    _restY = PointerY = rayY;
                }
                else
                {
                    PointerX = _restX + Click.X;
                    PointerY = _restY + Click.Y;
                }
                return step;
            }

            public void Rest(int frames = 30, float trigger = 0f, float x = 0f)
            {
                for (int i = 0; i < frames; i++)
                {
                    Next(trigger, x);
                }
            }
        }

        [Test]
        public void ThePullOfTheTriggerDoesNotMoveThePointer()
        {
            var hand = new Hand();
            hand.Rest();
            for (int i = 1; i <= 10; i++)
            {
                hand.Next(i * 0.1f, i * 0.2f);
                Assert.That(hand.PointerX, Is.EqualTo(0f));
            }
            Assert.That(hand.Click.Down, Is.True);
            Assert.That(hand.Click.Dragging, Is.False);
            for (int i = 9; i >= 0; i--)
            {
                bool down = hand.Click.Down;
                hand.Next(i * 0.1f, 2f - (9 - i) * 0.1f);
                if (down)
                {
                    Assert.That(hand.PointerX, Is.EqualTo(0f)); // the frame that lets go, too
                }
            }
            hand.Next(0f, 1f);
            Assert.That(hand.PointerX, Is.EqualTo(1f));
        }

        [TestCase(0.3f)]
        [TestCase(1.5f)]
        public void ASecondClickIsHeldAsTheFirst(float jerk)
        {
            var hand = new Hand();
            hand.Rest();
            for (int click = 0; click < 2; click++)
            {
                for (int i = 0; i < 8; i++)
                {
                    hand.Next(0f, 0f);
                }
                for (int i = 1; i <= 8; i++)
                {
                    hand.Next(i / 8f, jerk * i / 8f);
                    Assert.That(hand.PointerX, Is.EqualTo(0f));
                }
                for (int i = 7; i >= 0; i--)
                {
                    hand.Next(i / 8f, jerk * i / 8f);
                }
            }
        }

        [TestCase(0.2f, 0f)]
        [TestCase(0.35f, 0.015f)]
        public void ARestingFingerHoldsNothing(float level, float noise)
        {
            var hand = new Hand();
            hand.Rest(60, level);
            for (int i = 0; i < 300; i++)
            {
                float ray = i * 0.02f;
                hand.Next(level + (i % 2 == 0 ? noise : -noise), ray);
                Assert.That(hand.PointerX, Is.EqualTo(ray));
            }
            // And the pull that starts from there is seen.
            float at = 299 * 0.02f;
            hand.Next(level + 0.15f, at + 0.5f);
            hand.Next(0.8f, at + 1f);
            Assert.That(hand.PointerX, Is.EqualTo(at).Within(0.0006f));
            Assert.That(hand.Click.Down, Is.True);
        }

        [Test]
        public void ATriggerThatCreepsUpHoldsNothing()
        {
            var hand = new Hand();
            hand.Rest();
            for (int i = 0; i < 200; i++)
            {
                float trigger = i * 0.0015f, ray = i * 0.05f;
                hand.Next(trigger, ray);
                Assert.That(hand.PointerX, Is.EqualTo(ray));
            }
        }

        [Test]
        public void AHalfPulledTriggerLetsThePointerFollow()
        {
            var hand = new Hand();
            hand.Rest();
            for (int i = 1; i <= 5; i++)
            {
                hand.Next(i * 0.06f, 0f);
            }
            int waited = 0;
            while (hand.Click.Holding)
            {
                hand.Next(0.3f, 0f);
                Assert.That(++waited * Frame <= BasisSteadyClick.StallSeconds + 2f * Frame, Is.True);
            }
            for (int i = 1; i <= 40; i++)
            {
                hand.Next(0.3f, i * 0.1f);
                Assert.That(hand.PointerX, Is.EqualTo(i * 0.1f));
            }
            // Pulled on through there: held at the new place.
            hand.Rest(20, 0.3f, 4f);
            hand.Next(0.45f, 4.5f);
            hand.Next(0.7f, 5f);
            Assert.That(hand.PointerX, Is.EqualTo(4f).Within(0.0006f));
        }

        [Test]
        public void ARayThatLeavesDuringThePullIsFollowedAtOnce()
        {
            var hand = new Hand();
            hand.Rest();
            hand.Next(0.1f, 0f);
            hand.Next(0.2f, 1f);
            Assert.That(hand.PointerX, Is.EqualTo(0f));
            hand.Next(0.3f, BasisSteadyClick.PullSlack + 0.1f);
            Assert.That(hand.PointerX, Is.EqualTo(BasisSteadyClick.PullSlack + 0.1f));
            hand.Next(0.6f, 3.5f);
            Assert.That(hand.PointerX, Is.EqualTo(3.5f));
            Assert.That(hand.Click.Down, Is.True);
        }

        [Test]
        public void ASweepIsPressedWhereItArrives()
        {
            var hand = new Hand();
            hand.Rest();
            for (int i = 1; i <= 11; i++)
            {
                float trigger = Math.Max(0f, (i - 6) * 0.1f);
                hand.Next(trigger, i * 0.7f);
                Assert.That(hand.PointerX, Is.EqualTo(i * 0.7f));
            }
            Assert.That(hand.Click.Down, Is.True);
        }

        [Test]
        public void APressIsADragOnceTheRayHasLeft()
        {
            var hand = new Hand();
            hand.Rest();
            hand.Next(0.2f, 0f);
            hand.Next(1f, 1f); // the jerk counts for nothing
            hand.Next(1f, 1f + BasisSteadyClick.PressSlack - 0.05f);
            Assert.That(hand.Click.Dragging, Is.False);
            Assert.That(hand.PointerX, Is.EqualTo(0f));
            hand.Next(1f, 1f + BasisSteadyClick.PressSlack + 0.05f);
            Assert.That(hand.Click.Dragging, Is.True);
            for (float ray = 4f; ray < 10f; ray += 0.4f)
            {
                hand.Next(1f, ray);
                Assert.That(hand.PointerX, Is.EqualTo(ray).Within(0.0006f));
            }
            Assert.That(hand.Next(0f, 9.5f), Is.EqualTo(BasisSteadyClick.Step.Follow));
        }

        [Test]
        public void ASliderNeitherJumpsNorMovesAsItIsLetGo()
        {
            var hand = new Hand();
            hand.Rest(30);
            hand.Next(0.2f, 0f, fine: true);
            hand.Next(1f, 1f, fine: true);
            Assert.That(hand.PointerX, Is.EqualTo(0f));
            float last = 0f, ray = 1f;
            for (int i = 0; i < 60; i++)
            {
                ray += 0.1f;
                hand.Next(1f, ray, fine: true);
                Assert.That(hand.PointerX - last, Is.InRange(0f, 0.1f * (1f + BasisSteadyClick.CatchUp) + 0.001f));
                last = hand.PointerX;
            }
            Assert.That(hand.PointerX, Is.EqualTo(ray).Within(0.0006f)); // caught up
            for (float trigger = 0.9f; trigger > 0.4f; trigger -= 0.1f)
            {
                ray += 0.3f;
                hand.Next(trigger, ray, fine: true);
                Assert.That(hand.PointerX, Is.EqualTo(last).Within(0.0006f));
            }
            Assert.That(hand.Next(0.3f, ray, fine: true), Is.EqualTo(BasisSteadyClick.Step.Hold));
            Assert.That(hand.PointerX, Is.EqualTo(last).Within(0.0006f));
        }

        [Test]
        public void ALongPressStays()
        {
            var hand = new Hand();
            hand.Rest();
            hand.Next(0.3f, 0f);
            for (int i = 0; i < 270; i++)
            {
                hand.Next(1f, Mathf.Sin(i * 0.7f));
                Assert.That(hand.PointerX, Is.EqualTo(0f));
            }
            Assert.That(hand.Click.Dragging, Is.False);
        }

        [Test]
        public void AControlThatNeedsAnExactAimIsNeverHeld()
        {
            var hand = new Hand();
            for (int i = 0; i < 30; i++)
            {
                hand.Next(0f, 0f, steady: false);
            }
            for (int i = 1; i <= 10; i++)
            {
                Assert.That(hand.Next(i * 0.1f, i * 0.2f, steady: false), Is.EqualTo(BasisSteadyClick.Step.Follow));
                Assert.That(hand.Click.Holding, Is.False);
            }
        }

        [Test]
        public void ATriggerDownOnArrivalPressesNothingToHold()
        {
            var hand = new Hand();
            for (int i = 0; i < 20; i++)
            {
                Assert.That(hand.Next(1f, i), Is.EqualTo(BasisSteadyClick.Step.Follow));
            }
            Assert.That(hand.Click.Down, Is.True);
            Assert.That(hand.Click.Holding, Is.False);
        }

        [TestCase(0.3f, 0.999f, 0.99f)]
        [TestCase(1f, 0.99f, 0.98f)]
        [TestCase(1.5f, 0.96f, 0.95f)]
        public void TremblingHandsHitASmallButton(float tremor, float held, float pressed)
        {
            // 40 design px at 0.45 m: 1.27 degrees either side.
            var random = new System.Random(7);
            int clicks = 0, stayed = 0;
            const int Trials = 2000;
            for (int trial = 0; trial < Trials; trial++)
            {
                var hand = new Hand();
                float hertz = 8f + 4f * (float)random.NextDouble(), phase = (float)random.NextDouble() * (2f * Mathf.PI), angle = (float)random.NextDouble() * (2f * Mathf.PI);
                float jerk = 0.5f + 1.5f * (float)random.NextDouble(), towards = (float)random.NextDouble() * (2f * Mathf.PI), pull = 0.08f + 0.07f * (float)random.NextDouble();
                float smoothX = 0f, smoothY = 0f;
                bool wasDown = false, clicked = false, dragged = false;
                for (int i = 0; i < 90; i++)
                {
                    float t = i * Frame, into = Mathf.Clamp((t - 0.5f) / pull, 0f, 1f), shake = tremor * Mathf.Sin((2f * Mathf.PI) * hertz * t + phase);
                    float x = shake * Mathf.Cos(angle) + jerk * into * into * Mathf.Cos(towards), y = shake * Mathf.Sin(angle) + jerk * into * into * Mathf.Sin(towards);
                    smoothX += (x - smoothX) * (Frame / (Frame + 0.05f));
                    smoothY += (y - smoothY) * (Frame / (Frame + 0.05f));
                    float trigger = t < 0.75f ? into * 0.5f + (into >= 1f ? 0.4f : 0f) : Math.Max(0f, 0.9f - (t - 0.75f) * 8f);
                    hand.Next(trigger, smoothX, smoothY);
                    if (hand.Click.Down && !wasDown)
                    {
                        clicked = Math.Max(Math.Abs(hand.PointerX), Math.Abs(hand.PointerY)) <= 1.27f;
                    }
                    dragged |= hand.Click.Dragging;
                    wasDown = hand.Click.Down;
                }
                clicks += clicked ? 1 : 0;
                stayed += clicked && !dragged ? 1 : 0;
            }
            Assert.That(clicks >= held * Trials && stayed >= pressed * Trials, Is.True, $"{clicks} pressed, {stayed} clicked of {Trials}");
        }

        [Test]
        public void OnlyAControlThatMustBeAimedAtIsNotClickedWhenLetGoBesideIt()
        {
            var root = new GameObject("Root");
            try
            {
                GameObject Control(string name)
                {
                    var made = new GameObject(name, typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button));
                    made.transform.SetParent(root.transform, false);
                    return made;
                }
                GameObject plain = Control("Plain"), exact = Control("Exact"), neighbour = Control("Neighbour");
                var label = new GameObject("Label", typeof(UnityEngine.UI.Image));
                label.transform.SetParent(exact.transform, false);
                BasisExactClick.Mark(exact.transform);

                var press = new BasisPointerEventData(null) { rawPointerPress = plain };
                Assert.That(BasisExactClick.SlidOff(press, plain, neighbour), Is.False);
                Assert.That(BasisExactClick.SlidOff(press, plain, null), Is.False);

                press.rawPointerPress = exact;
                press.PressExact = true;
                Assert.That(BasisExactClick.SlidOff(press, exact, exact), Is.False);
                Assert.That(BasisExactClick.SlidOff(press, exact, label), Is.False);
                Assert.That(BasisExactClick.SlidOff(press, exact, neighbour), Is.True);
                Assert.That(BasisExactClick.SlidOff(press, exact, null), Is.True);

                // Marked while it is held.
                press.rawPointerPress = plain;
                press.PressExact = false;
                BasisExactClick.Mark(plain.transform);
                Assert.That(BasisExactClick.SlidOff(press, plain, neighbour), Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }
    }
}
