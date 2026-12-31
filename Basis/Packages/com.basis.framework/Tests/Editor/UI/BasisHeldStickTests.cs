using Basis.BasisUI;
using Basis.Scripts.BasisSdk.Interactions;
using Basis.Scripts.Common;
using Basis.Scripts.TransformBinders.BoneControl;
using NUnit.Framework;
using UnityEngine;

namespace Basis.Tests.UI
{
    /// <summary>The stick of the hand that holds something at a distance: up and down is for what it holds, sideways stays for turning and strafing.</summary>
    public class BasisHeldStickTests
    {
        private const BasisBoneTrackedRole Left = BasisBoneTrackedRole.LeftHand, Right = BasisBoneTrackedRole.RightHand;

        private GameObject _host;
        private BasisPickupInteractable _held;

        [SetUp]
        public void SetUp()
        {
            BasisPanelJoystickBind.Clear();
            GiveBack();
            _host = new GameObject("held at a distance");
            _host.SetActive(false);
            _held = _host.AddComponent<BasisPickupInteractable>();
        }

        [TearDown]
        public void TearDown()
        {
            GiveBack();
            Object.DestroyImmediate(_host);
        }

        private static void GiveBack()
        {
            foreach (BasisBoneTrackedRole role in new[] { Left, Right })
            {
                BasisPanelJoystickBind.Held(role).GiveBack();
                Push(role, Vector2.zero, null);
                BasisPanelJoystickBind.Held(role).GiveBack();
            }
        }

        private static float Push(BasisBoneTrackedRole role, Vector2 stick, BasisPickupInteractable held) => BasisPanelJoystickBind.HeldPush(role, held, stick);

        [TestCase(Left)]
        [TestCase(Right)]
        public void UpAndDownIsForWhatIsHeldAndSidewaysStaysThePlayers(BasisBoneTrackedRole role)
        {
            Push(role, Vector2.zero, _held);
            Vector2 up = new Vector2(0.3f, 1f);
            Assert.That(Push(role, up, _held), Is.EqualTo(1f));
            Assert.That(BasisPanelJoystickBind.LeftOver(role, up, up), Is.EqualTo(Vector2.zero));
            // The push keeps the direction it began in.
            Vector2 slipped = new Vector2(0.9f, 0.5f);
            Assert.That(Push(role, slipped, _held), Is.GreaterThan(0f));
            Assert.That(BasisPanelJoystickBind.LeftOver(role, slipped, slipped), Is.EqualTo(Vector2.zero));

            Push(role, Vector2.zero, _held);
            Vector2 sideways = new Vector2(1f, 0.3f);
            Assert.That(Push(role, sideways, _held), Is.Zero);
            Assert.That(BasisPanelJoystickBind.LeftOver(role, sideways, sideways), Is.EqualTo(new Vector2(1f, 0f)));
            Assert.That(BasisPanelJoystickBind.LeftOver(role == Left ? Right : Left, up, up), Is.EqualTo(up));
        }

        [Test]
        public void AStickAlreadyPushedAtTheGrabGoesOnWalkingUntilItRests()
        {
            Assert.That(Push(Left, Vector2.up, _held), Is.Zero);
            Assert.That(BasisPanelJoystickBind.LeftOver(Left, Vector2.up, Vector2.up), Is.EqualTo(Vector2.up));
            Push(Left, Vector2.zero, _held);
            Assert.That(Push(Left, Vector2.down, _held), Is.EqualTo(-1f));
        }

        [Test]
        public void AfterTheHoldItRestsBeforeItWalksAgain()
        {
            BasisHeldStick stick = new BasisHeldStick(BasisLocks.LeftThumbstick);
            stick.Read(_held, null, 0f);
            Assert.That(stick.Taken, Is.True);
            Assert.That(stick.Holder, Is.SameAs(_held));
            stick.Tick(false);
            stick.Tick(false);
            Assert.That(stick.Taken, Is.True);
            Assert.That(stick.Holder, Is.Null);
            stick.Tick(true);
            Assert.That(stick.Taken, Is.False);
        }

        [Test]
        public void WhatStopsThePlayerOrTheStickStopsThisToo()
        {
            BasisHeldStick stick = new BasisHeldStick(BasisLocks.LeftThumbstick);
            stick.Read(_held, null, 0f);
            foreach (string name in new[] { BasisLocks.Movement, BasisLocks.LeftThumbstick })
            {
                BasisLocks.LockContext context = BasisLocks.GetContext(name);
                context.Add(nameof(BasisHeldStickTests));
                float pushed = stick.Read(_held, BasisStickAxis.Vertical, 1f);
                context.Remove(nameof(BasisHeldStickTests));
                Assert.That(pushed, Is.Zero, name);
            }
            Assert.That(stick.Read(_held, BasisStickAxis.Vertical, 1f), Is.EqualTo(1f));
        }
    }
}
