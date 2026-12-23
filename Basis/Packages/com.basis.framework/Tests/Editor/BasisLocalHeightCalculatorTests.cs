using System.Reflection;
using Basis.BasisUI;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.Drivers;
using Basis.Scripts.TransformBinders;
using NUnit.Framework;
using UnityEngine;
using Role = Basis.Scripts.TransformBinders.BoneControl.BasisBoneTrackedRole;

namespace Basis.Framework.Tests
{
    public sealed class BasisLocalHeightCalculatorTests
    {
        private sealed class TestInput : BasisInput
        {
            public Vector3 NextPosition;
            public int Polls;
            public override void LateDoPollData()
            {
                Polls++;
                UnscaledDeviceCoord.position = NextPosition;
            }
            public override void ShowTrackedVisual() { }
            public override void PlayHaptic(float duration, float amplitude, float frequency) { }
            public override void PlaySoundEffect(string soundEffectName, float volume) { }
        }

        private GameObject rig;
        private TestInput head, left, right;
        private BasisDeviceManagement previousManager;
        private BasisLocalCameraDriver previousCamera;
        private float previousHeight, previousEyeOffset;
        private bool previousGenuine, previousSeated, previousIgnoreHands;

        [SetUp]
        public void SetUp()
        {
            previousManager = BasisDeviceManagement.Instance;
            previousCamera = BasisLocalCameraDriver.Instance;
            previousHeight = BasisHeightDriver.PlayerEyeHeight;
            previousEyeOffset = BasisHeightDriver.PlayerCenterEyeVerticalOffset;
            previousGenuine = BasisHeightDriver.HasGenuinePlayerEyeHeight;
            previousSeated = SMModuleSitStand.IsSteatedMode;
            previousIgnoreHands = BasisSettingsDefaults.IgnoreHandTrackingDevices.RawValue;

            rig = new GameObject("Height measurement test");
            rig.SetActive(false); // Keep the runtime tracking and camera lifecycle inactive.
            BasisDeviceManagement.Instance = rig.AddComponent<BasisDeviceManagement>();
            BasisLocalCameraDriver.Instance = rig.AddComponent<BasisLocalCameraDriver>();
            SMModuleSitStand.IsSteatedMode = false;
            head = Add<TestInput>(Role.CenterEye, Vector3.up * 1.7f);
            left = Add<TestInput>(Role.LeftFoot, new Vector3(-0.2f, BasisCalibrationMath.FootMountAllowanceMeters, 0f));
            right = Add<TestInput>(Role.RightFoot, new Vector3(0.2f, BasisCalibrationMath.FootMountAllowanceMeters, 0f));
            BasisLocalCameraDriver.Instance.BasisLockToInput = rig.AddComponent<BasisLockToInput>();
            BasisLocalCameraDriver.Instance.BasisLockToInput.BasisInput = head;
        }

        private T Add<T>(Role role, Vector3 position) where T : BasisInput
        {
            T input = rig.AddComponent<T>();
            typeof(BasisInput).GetField("trackedRole", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(input, role);
            input.hasRoleAssigned = true;
            input.UnscaledDeviceCoord.position = position;
            input.UnscaledDeviceCoord.rotation = Quaternion.identity;
            BasisDeviceManagement.Instance.AllInputDevices.Add(input);
            return input;
        }

        [TearDown]
        public void TearDown()
        {
            BasisSettingsDefaults.IgnoreHandTrackingDevices.RawValue = previousIgnoreHands;
            SMModuleSitStand.IsSteatedMode = previousSeated;
            BasisHeightDriver.HasGenuinePlayerEyeHeight = previousGenuine;
            BasisHeightDriver.PlayerCenterEyeVerticalOffset = previousEyeOffset;
            BasisHeightDriver.PlayerEyeHeight = previousHeight;
            BasisLocalCameraDriver.Instance = previousCamera;
            BasisDeviceManagement.Instance = previousManager;
            Object.DestroyImmediate(rig);
        }

        [Test]
        public void MeasurementsRefreshHeadAndFeetTogetherWhileBodyEvidenceUsesCachedPoses()
        {
            void QueueLift(float delta)
            {
                foreach (var input in new[] { head, left, right })
                    input.NextPosition = input.UnscaledDeviceCoord.position + Vector3.up * delta;
            }

            QueueLift(0.3f);
            Assert.IsTrue(BasisLocalHeightCalculator.TryGetTrackedFloor(head.UnscaledDeviceCoord.position, out float cached));
            Assert.AreEqual(0f, cached, 1e-5f);
            Assert.IsTrue(BasisLocalHeightCalculator.TryMeasureLiveEyeHeight(out float eye));
            Assert.AreEqual(1.7f, eye, 1e-5f);

            QueueLift(-0.5f);
            BasisLocalHeightCalculator.CalculatePlayerEyeHeight();
            Assert.IsTrue(BasisHeightDriver.HasGenuinePlayerEyeHeight);
            Assert.AreEqual(1.7f, BasisHeightDriver.PlayerEyeHeight, 1e-5f);
            Assert.AreEqual(2, head.Polls);
            Assert.AreEqual(2, left.Polls);
            Assert.AreEqual(2, right.Polls);
        }

        [Test]
        public void MissingFootUsesKnownLiftsAndLostHeadStopsMeasurement()
        {
            float oldPlayspace = BasisLocalPlayspaceMover.VerticalOffset;
            float oldGrounding = BasisHeightDriver.HeightModeGroundingOffset;
            try
            {
                BasisLocalPlayspaceMover.VerticalOffset = 0.2f;
                BasisHeightDriver.HeightModeGroundingOffset = 0.1f;
                head.NextPosition = Vector3.up * 2f;
                left.NextPosition = left.UnscaledDeviceCoord.position;
                right.IsLinked = true;
                Assert.IsTrue(BasisLocalHeightCalculator.TryMeasureLiveEyeHeight(out float eye));
                Assert.AreEqual(1.7f, eye, 1e-5f);
                Assert.AreEqual(0, right.Polls);

                head.PoseLost = true;
                Assert.IsFalse(BasisLocalHeightCalculator.TryMeasureLiveEyeHeight(out _));
                Assert.AreEqual(1, left.Polls);
            }
            finally
            {
                BasisLocalPlayspaceMover.VerticalOffset = oldPlayspace;
                BasisHeightDriver.HeightModeGroundingOffset = oldGrounding;
            }
        }

        [Test]
        public void DuplicateLiveFootRejectsFloorUntilItsPoseIsLost()
        {
            var duplicate = Add<TestInput>(Role.RightFoot, right.UnscaledDeviceCoord.position);
            Assert.IsFalse(BasisLocalHeightCalculator.TryGetTrackedFloor(head.UnscaledDeviceCoord.position, out _));
            duplicate.PoseLost = true;
            Assert.IsTrue(BasisLocalHeightCalculator.TryGetTrackedFloor(head.UnscaledDeviceCoord.position, out _));
        }

        [Test]
        public void CachedFloorWithIndexedTrackerNamesDoesNotAllocate()
        {
            BasisSettingsDefaults.IgnoreHandTrackingDevices.RawValue = true;
            left.DeviceSerial = "  LHR-001  ";
            left.UniqueDeviceIdentifier = "4|vr_tracker_vive_3_0";
            right.UniqueDeviceIdentifier = "7|vr_tracker_vive_3_0";
            var headPosition = head.UnscaledDeviceCoord.position;
            Assert.IsTrue(BasisLocalHeightCalculator.TryGetTrackedFloor(headPosition, out _));
            long before = System.GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
                BasisLocalHeightCalculator.TryGetTrackedFloor(headPosition, out _);
            long allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0L, allocated);
        }

        [Test]
        public void LinkedLostIgnoredAndTouchInputsCannotSupplyAMissingFoot()
        {
            bool HasFloor() => BasisLocalHeightCalculator.TryGetTrackedFloor(head.UnscaledDeviceCoord.position, out _);
            Assert.IsTrue(HasFloor());
            right.IsLinked = true;
            Assert.IsFalse(HasFloor());
            right.IsLinked = false;
            right.PoseLost = true;
            Assert.IsFalse(HasFloor());
            right.PoseLost = false;
            right.DeviceSerial = "HANDR";
            BasisSettingsDefaults.IgnoreHandTrackingDevices.RawValue = true;
            Assert.IsFalse(HasFloor());
            Add<BasisTouchInputDevice>(Role.RightFoot, right.UnscaledDeviceCoord.position);
            Assert.IsFalse(HasFloor());
            BasisSettingsDefaults.IgnoreHandTrackingDevices.RawValue = false;
            Assert.IsTrue(HasFloor());
        }
    }
}
