using Basis.Scripts.Device_Management;
using Basis.Scripts.Drivers;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
namespace Basis.Tests.Devices
{
    /// <summary>The tracker layer and the body layer: both start from the raw device, and a hand and its controller stay together.</summary>
    public class BasisTrackerSmoothingTests
    {
        private const float FrameTime = 1f / 90f;
        private static readonly Vector3 HandOffset = new Vector3(0.02f, -0.05f, -0.11f), TipOffset = new Vector3(0f, 0.01f, 0.06f);
        private static readonly Quaternion HandTurn = BasisDeviceOffsetMath.FromEuler(new Vector3(80f, 69f, 150f));
        private static BasisSmoothingProfile Preset(string name)
        {
            Assert.That(BasisSmoothingProfiles.TryGetPreset(name, out BasisSmoothingProfile profile), Is.True);
            return profile;
        }
        private static void DeviceAt(int frame, float speed, float noise, out Vector3 position, out Quaternion rotation)
        {
            float time = frame * FrameTime;
            Vector3 shake = new Vector3(Mathf.Sin(frame * 12.9898f), Mathf.Sin(frame * 78.233f), Mathf.Sin(frame * 37.719f)) * noise;
            position = new Vector3(0.2f + speed * time, 1.1f, 0.4f) + shake;
            rotation = BasisDeviceOffsetMath.FromEuler(new Vector3(20f + shake.x * 300f, speed * 40f * time, 5f + shake.y * 300f));
        }
        private static float Angle(Quaternion a, Quaternion b)
        {
            Quaternion step = a * BasisDeviceOffsetMath.Inverse(b);
            return 2f * Mathf.Rad2Deg * Mathf.Atan2(Mathf.Sqrt(step.x * step.x + step.y * step.y + step.z * step.z), Mathf.Abs(step.w));
        }
        [TestCase(0f, 0.001f)]
        [TestCase(2f, 0.001f)]
        [TestCase(2f, 0f)]
        public void HandAndControllerStayTogether(float speed, float noise)
        {
            BasisSmoothingProfile light = Preset(BasisSmoothingProfiles.PresetLight);
            Assert.That(BasisTrackerSmoothing.TryGetTuning(in light, 1f, FrameTime, out float4 positionTuning, out float4 rotationTuning), Is.True);
            BasisDeviceFilterState state = default;
            float apart = 0f, turned = 0f, tipApart = 0f, moved = 0f;
            for (int frame = 1; frame <= 270; frame++)
            {
                DeviceAt(frame, speed, noise, out Vector3 device, out Quaternion deviceTurn);
                BasisDeviceOffsetMath.Compose(device, deviceTurn, HandOffset, HandTurn, out Vector3 hand, out Quaternion handTurn);
                Vector3 filtered = hand;
                Quaternion filteredTurn = handTurn;
                BasisTrackerSmoothing.Filter(ref state, frame, FrameTime, positionTuning, rotationTuning, ref filtered, ref filteredTurn);
                filtered = BasisFilterMath.LimitTrail(filtered, hand, light.HandPositionTrail);
                filteredTurn = BasisFilterMath.LimitTrail(filteredTurn, handTurn, light.HandRotationTrail);
                Vector3 shown = device;
                Quaternion shownTurn = deviceTurn;
                BasisTrackerSmoothing.Carry(hand, handTurn, filtered, filteredTurn, ref shown, ref shownTurn);
                BasisDeviceOffsetMath.Compose(shown, shownTurn, HandOffset, HandTurn, out Vector3 handOnController, out Quaternion handTurnOnController);
                apart = Mathf.Max(apart, (handOnController - filtered).magnitude);
                turned = Mathf.Max(turned, Angle(handTurnOnController, filteredTurn));
                moved = Mathf.Max(moved, (filtered - hand).magnitude);

                // The device is read once more before the picture: its tip follows the shown device, not the newer pose.
                DeviceAt(frame + 1, speed, noise, out Vector3 later, out Quaternion laterTurn);
                BasisDeviceOffsetMath.Compose(later, laterTurn, TipOffset, Quaternion.identity, out Vector3 tip, out Quaternion tipTurn);
                BasisTrackerSmoothing.Carry(later, laterTurn, shown, shownTurn, ref tip, ref tipTurn);
                tipApart = Mathf.Max(tipApart, (tip - (shown + shownTurn * TipOffset)).magnitude);
            }
            Assert.That(apart, Is.LessThan(2e-6f), "hand and controller, metres");
            Assert.That(turned, Is.LessThan(0.02f), "hand and controller, degrees");
            Assert.That(tipApart, Is.LessThan(2e-6f), "pointer origin and controller, metres");
            Assert.That(moved, Is.LessThan(0.0101f), "the hand trails its device by no more than Light allows");
            if (speed > 0f)
            {
                Assert.That(moved, Is.GreaterThan(0.006f), "the hand was really smoothed");
            }
        }
        [Test]
        public void TheSecondLayerDoesNotAddItsDelayToTheFirst()
        {
            BasisSmoothingProfile light = Preset(BasisSmoothingProfiles.PresetLight), heavy = Preset(BasisSmoothingProfiles.PresetHeavy);
            BasisTrackerSmoothing.TryGetTuning(in light, 1f, FrameTime, out float4 lightPosition, out float4 lightRotation);
            BasisTrackerSmoothing.TryGetTuning(in heavy, 1f, FrameTime, out float4 heavyPosition, out float4 heavyRotation);
            BasisDeviceFilterState tracker = default, body = default, bodyAlone = default;
            for (int frame = 1; frame <= 180; frame++)
            {
                DeviceAt(frame, 0.5f, 0.001f, out Vector3 raw, out Quaternion rawTurn);
                Vector3 shown = raw, limb = raw, alone = raw;
                Quaternion shownTurn = rawTurn, limbTurn = rawTurn, aloneTurn = rawTurn;
                BasisTrackerSmoothing.Filter(ref bodyAlone, frame, FrameTime, lightPosition, lightRotation, ref alone, ref aloneTurn);
                BasisTrackerSmoothing.Filter(ref tracker, frame, FrameTime, heavyPosition, heavyRotation, ref shown, ref shownTurn);
                BasisTrackerSmoothing.Filter(ref body, frame, FrameTime, lightPosition, lightRotation, ref limb, ref limbTurn);
                Assert.That(limb.x, Is.EqualTo(alone.x));
                Assert.That(limbTurn.y, Is.EqualTo(aloneTurn.y));
            }
        }
        [Test]
        public void AFilterThatWasOffStartsOnTheRawPose()
        {
            BasisSmoothingProfile heavy = Preset(BasisSmoothingProfiles.PresetHeavy);
            BasisTrackerSmoothing.TryGetTuning(in heavy, 1f, FrameTime, out float4 positionTuning, out float4 rotationTuning);
            BasisDeviceFilterState state = default;
            Vector3 position = Vector3.zero;
            Quaternion rotation = Quaternion.identity;
            BasisTrackerSmoothing.Filter(ref state, 5, FrameTime, positionTuning, rotationTuning, ref position, ref rotation);
            position = Vector3.right;
            BasisTrackerSmoothing.Filter(ref state, 6, FrameTime, positionTuning, rotationTuning, ref position, ref rotation);
            Assert.That(position.x, Is.LessThan(1f));
            position = Vector3.right * 3f;
            BasisTrackerSmoothing.Filter(ref state, 40, FrameTime, positionTuning, rotationTuning, ref position, ref rotation);
            Assert.That(position.x, Is.EqualTo(3f));
        }
        [Test]
        public void MotionSensorsAreCalmAtRestAndFollowQuickly()
        {
            float Largest(string preset, System.Func<int, float> path)
            {
                BasisSmoothingProfile profile = Preset(preset);
                BasisTrackerSmoothing.TryGetTuning(in profile, BasisSmoothingValues.Default.Amount, FrameTime, out float4 positionTuning, out float4 rotationTuning);
                BasisDeviceFilterState state = default;
                float largest = 0f;
                for (int frame = 1; frame <= 180; frame++)
                {
                    Vector3 position = new Vector3(path(frame), 0f, 0f);
                    Quaternion rotation = Quaternion.identity;
                    BasisTrackerSmoothing.Filter(ref state, frame, FrameTime, positionTuning, rotationTuning, ref position, ref rotation);
                    largest = frame > 90 ? Mathf.Max(largest, Mathf.Abs(position.x - (path(frame) + path(frame - 1)) * 0.5f)) : largest;
                }
                return largest;
            }
            float Moving(int frame) => frame * FrameTime;
            float Trembling(int frame) => frame % 2 == 0 ? 0.0005f : -0.0005f;
            Assert.That(Largest(BasisSmoothingProfiles.PresetInertial, Moving), Is.LessThan(Largest(BasisSmoothingProfiles.PresetHeavy, Moving) * 0.6f), "trails a movement of 1 m/s");
            Assert.That(Largest(BasisSmoothingProfiles.PresetInertial, Trembling), Is.LessThan(0.0002f), "keeps less than half of 0.5 mm");
        }
        [Test]
        public void StrengthZeroTurnsItOff()
        {
            BasisSmoothingProfile light = Preset(BasisSmoothingProfiles.PresetLight);
            Assert.That(BasisTrackerSmoothing.TryGetTuning(in light, 0f, FrameTime, out _, out _), Is.False);
            Assert.That(BasisTrackerSmoothing.TryGetTuning(in light, 0.5f, FrameTime, out float4 half, out _), Is.True);
            Assert.That(half.x, Is.EqualTo(light.MinCutoff / 0.5f));
        }
    }
}
