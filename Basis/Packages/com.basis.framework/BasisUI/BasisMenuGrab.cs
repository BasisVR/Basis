using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Common;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.Drivers;
using Basis.Scripts.TransformBinders.BoneControl;
using Basis.Scripts.UI;
using Basis.BasisUI.Styling;
using UnityEngine;

namespace Basis.BasisUI
{
    /// <summary>
    /// Grip on the open menu takes hold of all of it where the beam meets it. It stays out there and swings after the
    /// hand on the bend of the beam, keeps facing the player, and the right thumbstick moves it nearer or further.
    /// Works in the play space, so walking and turning are not swings.
    /// </summary>
    public sealed class BasisMenuGrab
    {
        private const string LockOwner = nameof(BasisMenuGrab);
        private const float MetresPerSecond = 0.75f;
        private const float StickDeadZone = 0.15f;
        private const float MinMetres = 0.15f;
        private const float MaxMetres = 3f;
        private const float GlideMetres = 0.25f;
        private const float SlackShare = 0.35f;
        private const float HeadFollowTime = 0.3f;
        private const float SteepestDegrees = 70f;

        private readonly BasisLocks.LockContext _leftStick = BasisLocks.GetContext(BasisLocks.LeftThumbstick);
        private readonly BasisLocks.LockContext _rightStick = BasisLocks.GetContext(BasisLocks.RightThumbstick);

        // Told apart from the hand: a controller that went away still has to give the sticks back.
        private bool _held;
        private bool _hasSticks;
        private BasisInput _hand;
        private bool _gliding;
        private bool _leftGrip;
        private bool _rightGrip;
        private float _distance;
        private BasisMenuSwing _swing;
        private Vector3 _head;
        private Vector3 _from;
        private Vector3 _to;
        private Vector3 _heldAt;
        private Quaternion _turn;

        /// <summary>Whether the menu is being moved, by a hand or by what is left of its swing.</summary>
        public bool Moving => _held || _gliding;

        /// <param name="menu">Where the menu is in the world. Changed when this returns true.</param>
        public bool Tick(Transform root, ref Pose menu)
        {
            BasisLocalPlayer player = BasisLocalPlayer.Instance;
            if (player == null || !BasisLocalCameraDriver.HasInstance)
            {
                End();
                return false;
            }

            // A stick still pushed when the menu is let go would turn or move the player.
            if (_hasSticks && !_held && SticksRest())
            {
                GiveSticksBack();
            }

            player.PlayerSelf.GetPositionAndRotation(out Vector3 origin, out Quaternion facing);
            Quaternion inverse = Quaternion.Inverse(facing);
            BasisLocalCameraDriver.GetPositionAndRotation(out Vector3 eye, out _);
            Vector3 head = inverse * (eye - origin);
            float time = Time.unscaledDeltaTime;

            TryTake(root, menu, origin, inverse, head);
            if (!Moving)
            {
                return false;
            }

            _head = Vector3.Lerp(_head, head, 1f - Mathf.Exp(-time / HeadFollowTime));
            float scale = Scale;
            if (_held && !StillHeld(_hand))
            {
                LetGo(scale);
            }

            Vector3 aim = default;
            if (_held)
            {
                Ray ray = _hand.BasisPointRaycaster.ray;
                aim = ray.direction;
                _from = ray.origin;
                _distance = Mathf.Clamp(_distance + ReadStick() * MetresPerSecond * scale * time, MinMetres * scale, MaxMetres * scale);
                _swing.Pull(inverse * (ray.GetPoint(_distance) - origin), Give, _distance * SlackShare, time);
            }
            else
            {
                _gliding = _swing.Glide(time);
            }

            Quaternion turn = Facing(_swing.Point - _head) * _turn;
            menu.rotation = facing * turn;
            menu.position = origin + facing * (_swing.Point - turn * _heldAt);
            _to = origin + facing * _swing.Point;
            if (_held)
            {
                _hand.BasisUIRaycast.DrawHeld(_to, aim);
            }
            return true;
        }

        /// <summary>The menu could not go where the hand wanted it and was put back by this much. The beam gets no longer than that.</summary>
        public void KeepWithin(Vector3 back)
        {
            if (_held)
            {
                _distance = Mathf.Min(_distance, Vector3.Distance(_from, _to - back));
            }
        }

        public void End()
        {
            Free();
            GiveSticksBack();
            _gliding = false;
        }

        private static float Give => UiLook.ReducedMotion || !BasisSettingsDefaults.InteractionMotion.RawValue
            ? 0f
            : BasisSettingsDefaults.ActiveGrabCurve.RawValue;

        private static float Scale
        {
            get
            {
                float scale = BasisHeightDriver.AvatarToDefaultRatioScaledWithAvatarScale;
                return float.IsNaN(scale) || float.IsInfinity(scale) || scale <= 0f ? 1f : scale;
            }
        }

        private void TryTake(Transform root, Pose menu, Vector3 origin, Quaternion inverse, Vector3 head)
        {
            BasisInput left = HandOf(BasisBoneTrackedRole.LeftHand);
            BasisInput right = HandOf(BasisBoneTrackedRole.RightHand);
            BasisInput taker = null;
            if (Pressed(right, ref _rightGrip) && IsOnMenu(right, root))
            {
                taker = right;
            }
            if (Pressed(left, ref _leftGrip) && taker == null && IsOnMenu(left, root))
            {
                taker = left;
            }
            if (taker == null || _held)
            {
                return;
            }

            _held = true;
            _hand = taker;
            _gliding = false;
            _head = head;
            Vector3 point = taker.BasisUIRaycast.SurfacePoint;
            _distance = Vector3.Distance(taker.BasisPointRaycaster.ray.origin, point);
            _swing.Take(inverse * (point - origin));
            Quaternion turned = inverse * menu.rotation;
            _heldAt = Quaternion.Inverse(turned) * (_swing.Point - inverse * (menu.position - origin));
            _turn = Quaternion.Inverse(Facing(_swing.Point - _head)) * turned;

            taker.BasisUIRaycast.HoldsMenu = true;
            GiveSticksBack();
            _hasSticks = true;
            _rightStick.Add(LockOwner);
            if (right == null)
            {
                _leftStick.Add(LockOwner);
            }
            Tap(taker, 0.05f, 0.4f);
        }

        private void LetGo(float scale)
        {
            if (_hand != null)
            {
                Tap(_hand, 0.02f, 0.15f);
            }
            Free();
            _gliding = Give > 0f;
            _swing.Release(GlideMetres * scale);
        }

        private void Free()
        {
            if (!_held)
            {
                return;
            }
            if (_hand != null && _hand.BasisUIRaycast != null)
            {
                _hand.BasisUIRaycast.HoldsMenu = false;
            }
            _held = false;
            _hand = null;
        }

        private void GiveSticksBack()
        {
            if (!_hasSticks)
            {
                return;
            }
            _hasSticks = false;
            _leftStick.Remove(LockOwner);
            _rightStick.Remove(LockOwner);
        }

        private static bool SticksRest()
        {
            BasisInput right = HandOf(BasisBoneTrackedRole.RightHand);
            BasisInput hand = right != null ? right : HandOf(BasisBoneTrackedRole.LeftHand);
            return hand == null || hand.CurrentInputState.Primary2DAxisDeadZoned.magnitude < StickDeadZone;
        }

        private static bool Pressed(BasisInput hand, ref bool was)
        {
            bool down = hand != null && hand.CurrentInputState.GripButton;
            bool pressed = down && !was;
            was = down;
            return pressed;
        }

        private static bool StillHeld(BasisInput hand) =>
            hand != null && hand.PointerActive && hand.BasisUIRaycast != null && hand.BasisPointRaycaster != null && hand.CurrentInputState.GripButton;

        private static bool IsOnMenu(BasisInput hand, Transform root)
        {
            BasisUIRaycast ui = hand.BasisUIRaycast;
            return ui != null && hand.PointerActive && ui.HadRaycastUITarget && ui.WasCorrectLayer
                && ui.HitCollider != null && ui.HitCollider.transform.IsChildOf(root)
                && (ui.CurrentEventData == null || !ui.CurrentEventData.WasLastDown);
        }

        private static BasisInput HandOf(BasisBoneTrackedRole wanted)
        {
            BasisDeviceManagement devices = BasisDeviceManagement.Instance;
            if (devices == null || devices.AllInputDevices == null)
            {
                return null;
            }
            int count = devices.AllInputDevices.Count;
            for (int index = 0; index < count; index++)
            {
                BasisInput device = devices.AllInputDevices[index];
                if (device != null && device.HasControl && device.HasRaycaster && device.TryGetRole(out BasisBoneTrackedRole role) && role == wanted)
                {
                    return device;
                }
            }
            return null;
        }

        private float ReadStick()
        {
            BasisInput hand = HandOf(BasisBoneTrackedRole.RightHand);
            float stick = (hand != null ? hand : _hand).CurrentInputState.Primary2DAxisDeadZoned.y;
            return Mathf.Abs(stick) < StickDeadZone ? 0f : stick;
        }

        /// <summary>Which way the menu is seen from the head, without lean. It stops tipping before it is overhead or underfoot.</summary>
        private static Quaternion Facing(Vector3 way)
        {
            float level = new Vector2(way.x, way.z).magnitude;
            float yaw = Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg;
            float pitch = Mathf.Clamp(-Mathf.Atan2(way.y, level) * Mathf.Rad2Deg, -SteepestDegrees, SteepestDegrees);
            return Quaternion.Euler(pitch, yaw, 0f);
        }

        private static void Tap(BasisInput hand, float seconds, float strength)
        {
            if (BasisSettingsDefaults.InteractionHaptics.RawValue)
            {
                hand.PlayHaptic(seconds, strength, 0.5f);
            }
        }
    }
}
