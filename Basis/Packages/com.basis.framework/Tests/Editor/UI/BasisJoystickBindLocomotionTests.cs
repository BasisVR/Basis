using System.Reflection;
using Basis.BasisUI;
using Basis.Scripts.TransformBinders.BoneControl;
using NUnit.Framework;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Basis.Tests.UI
{
    /// <summary>
    /// A thumbstick handed to a slider must move that slider and nothing else.
    ///
    /// <para>A stick is never pushed exactly forward, so a push belongs to the direction it starts
    /// in until the stick is back at centre: none of a sweep reaches <c>MovementVector</c> or
    /// <c>Rotation</c>, where it would strafe, turn or unplant the feet, and a push in the free
    /// direction still walks or turns.</para>
    ///
    /// <para>The dispatch role is private, and the alternative is standing up a local player and a
    /// device to assert one axis.</para>
    /// </summary>
    [NoAutoStaticsCleanup]
    public class BasisJoystickBindLocomotionTests
    {
        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Static;
        private const BasisBoneTrackedRole Left = BasisBoneTrackedRole.LeftHand, Right = BasisBoneTrackedRole.RightHand;

        private static readonly FieldInfo DispatchRoleField = typeof(BasisActionDriver).GetField("s_DispatchRole", Private);
        private static readonly MethodInfo LocomotionAxisMethod = typeof(BasisActionDriver).GetMethod("LocomotionAxis", Private);

        private object _savedDispatchRole;
        private float _now;

        private sealed class Dial : BasisJoystickTarget
        {
            public float Value = 5f;
            public int Written;
            public bool Usable = true, Alive = true;
            public override string Label => "Dial";
            public override bool IsAlive => Alive;
            public override bool CanMove => Usable;
            public override float Current => Value;
            public override bool IsSameAs(BasisJoystickTarget other) => ReferenceEquals(this, other);
            public override bool TryReadRange(out float min, out float max, out bool wholeNumbers)
            {
                min = 0f;
                max = 10f;
                wholeNumbers = false;
                return true;
            }
            public override void Begin()
            {
            }
            public override void Move(float value, bool notify) => Value = value;
            public override void End(float value)
            {
                Value = value;
                Written++;
            }
        }

        [SetUp]
        public void SetUp()
        {
            Assert.That(DispatchRoleField, Is.Not.Null, "BasisActionDriver.s_DispatchRole was renamed; this test needs updating.");
            Assert.That(LocomotionAxisMethod, Is.Not.Null, "BasisActionDriver.LocomotionAxis was renamed; this test needs updating.");
            _savedDispatchRole = DispatchRoleField.GetValue(null);
            _now = 1f;
            BasisPanelJoystickBind.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            BasisPanelJoystickBind.Clear();
            DispatchedAxis(Left, Vector2.zero);
            DispatchedAxis(Right, Vector2.zero);
            DispatchRoleField.SetValue(null, _savedDispatchRole);
        }

        private static Vector2 DispatchedAxis(BasisBoneTrackedRole role, Vector2 axis)
        {
            DispatchRoleField.SetValue(null, role);
            return (Vector2)LocomotionAxisMethod.Invoke(null, new object[] { axis, axis });
        }

        /// <summary>Ten frames of a hundredth of a second.</summary>
        private void Push(BasisBoneTrackedRole role, Vector2 stick)
        {
            for (int Index = 0; Index < 10; Index++)
            {
                _now += 0.01f;
                BasisPanelJoystickBind.Advance(hand => hand == role ? stick : Vector2.zero, 0.01f, _now);
            }
        }

        [Test]
        public void AnUnboundStickIsPassedThrough()
        {
            Vector2 pushed = new Vector2(0.4f, 0.9f);
            Assert.That(DispatchedAxis(Left, pushed), Is.EqualTo(pushed));
        }

        [Test]
        public void ASweepDrivesNothingElse()
        {
            BasisPanelJoystickBind.Bind(new Dial(), Left);

            // Pushed forward to move the value, with the sideways wobble a thumb always adds, all
            // the way back to centre.
            Assert.That(DispatchedAxis(Left, new Vector2(0.3f, 0.9f)), Is.EqualTo(Vector2.zero));
            Assert.That(DispatchedAxis(Left, new Vector2(0.9f, 0.3f)), Is.EqualTo(Vector2.zero));
            Assert.That(DispatchedAxis(Left, new Vector2(0.1f, 0f)), Is.EqualTo(Vector2.zero));
        }

        [Test]
        public void TheFreeDirectionStillWalksAndTurns()
        {
            Dial dial = new Dial();
            BasisPanelJoystickBind.Bind(dial, Right);

            Assert.That(DispatchedAxis(Right, new Vector2(-1f, 0.2f)), Is.EqualTo(new Vector2(-1f, 0f)));
            Push(Right, new Vector2(-0.3f, 0.9f));
            Assert.That(dial.Value, Is.EqualTo(5f), "The push began sideways.");

            Push(Right, Vector2.zero);
            BasisPanelJoystickBind.Bind(new Dial(), Right, BasisStickAxis.Horizontal);
            Assert.That(DispatchedAxis(Right, new Vector2(-1f, 0.2f)), Is.EqualTo(Vector2.zero));
        }

        [Test]
        public void TheOtherHandKeepsItsStick()
        {
            BasisPanelJoystickBind.Bind(new Dial(), Left);

            Vector2 pushed = new Vector2(0.6f, -0.8f);
            Assert.That(DispatchedAxis(Right, pushed), Is.EqualTo(pushed),
                "A bind costs locomotion on the hand that was given away and nothing else.");
        }

        [TestCase(BasisStickAxis.Vertical, false, 6f)]
        [TestCase(BasisStickAxis.Vertical, true, 4f)]
        [TestCase(BasisStickAxis.Horizontal, false, 6f)]
        [TestCase(BasisStickAxis.Horizontal, true, 4f)]
        public void TheStickMovesTheValueAndWritesItOnce(BasisStickAxis axis, bool invert, float expected)
        {
            Dial dial = new Dial();
            BasisPanelJoystickBind.Bind(dial, Left, axis, invert, 1f);

            Push(Left, axis == BasisStickAxis.Vertical ? Vector2.up : Vector2.right);
            Assert.That(dial.Value, Is.EqualTo(expected).Within(0.001f));
            Assert.That(dial.Written, Is.Zero);
            Push(Left, Vector2.zero);
            Assert.That(dial.Value, Is.EqualTo(expected).Within(0.001f));
            Assert.That(dial.Written, Is.EqualTo(1));
        }

        [Test]
        public void ANewBindTakesTheDirectionAndASliderHasOneStick()
        {
            Dial first = new Dial(), second = new Dial();
            BasisPanelJoystickBind.Bind(first, Left, sweepSeconds: 1f);
            Push(Left, Vector2.up);
            BasisPanelJoystickBind.Bind(second, Left, sweepSeconds: 1f);
            Assert.That(first.Written, Is.EqualTo(1), "Its sweep is written out.");

            BasisPanelJoystickBind.Bind(second, Right, BasisStickAxis.Horizontal);
            Assert.That(BasisPanelJoystickBind.CapturesStick(Left), Is.False);
            Assert.That(BasisPanelJoystickBind.IsTaken(Right, BasisStickAxis.Horizontal), Is.True);
            Assert.That(BasisPanelJoystickBind.IsTaken(Right, BasisStickAxis.Vertical), Is.False);
        }

        [Test]
        public void WhatIsGoneGivesItsStickBackAndWhatCannotBeUsedRests()
        {
            Dial dial = new Dial { Usable = false };
            BasisPanelJoystickBind.Bind(dial, Left, sweepSeconds: 1f);
            Push(Left, Vector2.up);
            Assert.That(dial.Value, Is.EqualTo(5f));
            dial.Alive = false;
            Push(Left, Vector2.zero);
            Assert.That(BasisPanelJoystickBind.HasBinding, Is.False);
        }
    }
}
