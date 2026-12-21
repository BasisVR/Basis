using System.Collections.Generic;
using System.Reflection;
using Basis.BasisUI;
using Basis.Scripts.Avatar;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Device_Management.Devices;
using NUnit.Framework;
using UnityEngine;
using Role = Basis.Scripts.TransformBinders.BoneControl.BasisBoneTrackedRole;
using Classifier = Basis.Scripts.Avatar.BasisConstellationClassifier;
using TrackerCalibration = Basis.Scripts.Avatar.BasisAvatarIKStageCalibration;

namespace Basis.Tests.Calibration
{
    public sealed class BasisTrackerCalibrationTests
    {
        static BasisConstellationSample Sample(float lateral, float height = 0.05f, float depth = 0f) =>
            new BasisConstellationSample
            {
                HeightRatio = height, LateralRatio = lateral, DepthRatio = depth, DepthLocal = depth * 1.7f, ForcedRole = -1,
            };

        static BasisConstellationResult Classify(BasisConstellationSample[] samples, System.Func<Role, bool> enabled = null) =>
            Classifier.Classify(samples, samples.Length, BasisConstellationHand.None, BasisConstellationHand.None, 1f, enabled);

        [Test]
        public void Stance_RequiresBothSidesAndResistsOutboardStrays()
        {
            var left = Sample(-0.13f);
            var right = Sample(0.13f);
            var inside = Sample(0.19f);
            var outside = Sample(0.55f);
            Assert.AreEqual(Classifier.DefaultStanceRatio, Classify(new[] { inside }).StanceReach);
            Assert.AreEqual(Classifier.DefaultStanceRatio, Classify(new[] { left, outside }).StanceReach);
            Assert.AreEqual(0.13f, Classify(new[] { left, right, inside }).StanceReach, 1e-5f);
            var inboard = Classify(new[] { Sample(-0.04f, 0.16f), right, left });
            Assert.AreEqual(0.13f, inboard.StanceReach, 1e-5f);
            Assert.AreEqual(0.05f, inboard.Priors[Classifier.FindPriorIndex(inboard.Priors, Role.LeftFoot)].ExpectedHeightRatio, 1e-5f);
            var result = Classify(new[] { inside, outside, right, left });
            Assert.AreEqual(0.13f, result.StanceReach, 1e-5f);
            Assert.IsFalse(result.TryGetRole(1, out _));
            Assert.AreEqual(Classifier.DefaultStanceRatio, Classify(new[] { left, right, inside, outside, Sample(-0.17f) }).StanceReach);
        }

        [TestCase(false, false, 2)]
        [TestCase(true, false, 3)]
        [TestCase(false, true, 3)]
        [TestCase(true, true, 4)]
        public void Stance_CountsEachEnabledToeAndAlwaysAllowsTwoFeet(bool leftToe, bool rightToe, int capacity)
        {
            bool Enabled(Role role) => (role == Role.LeftToes && leftToe) || (role == Role.RightToes && rightToe);
            var samples = new List<BasisConstellationSample> { Sample(-0.14f, 0.08f), Sample(0.14f, 0.08f) };
            if (leftToe) samples.Add(Sample(-0.15f, 0.02f, 0.12f));
            if (rightToe) samples.Add(Sample(0.15f, 0.02f, 0.12f));
            Assert.AreEqual(capacity, samples.Count);
            Assert.AreEqual(0.14f, Classify(samples.ToArray(), Enabled).StanceReach, 1e-5f);
            samples.Add(Sample(0.17f, 0.16f));
            var crowded = Classify(samples.ToArray(), Enabled);
            Assert.AreEqual(Classifier.DefaultStanceRatio, crowded.StanceReach);
            Assert.AreEqual(0.05f, crowded.Priors[Classifier.FindPriorIndex(crowded.Priors, Role.LeftFoot)].ExpectedHeightRatio);
        }

        [Test]
        public void ReusedPrediction_ResetsAssignmentsAndMeasuredPriorsWhenSettingsChange()
        {
            var samples = new[] { Sample(-0.14f, 0.09f), Sample(0.14f, 0.09f) };
            var result = Classify(samples);
            var roles = result.AssignedRole;
            var priors = result.Priors;
            Assert.AreEqual(2, result.AssignedCount);
            samples[1].NearOrigin = true;
            Classifier.ClassifyInto(samples, samples.Length, default, default, 1f, _ => false, result);
            Assert.AreSame(roles, result.AssignedRole);
            Assert.AreSame(priors, result.Priors);
            Assert.AreEqual(0, result.AssignedCount);
            Assert.AreEqual(Classifier.DefaultStanceRatio, result.StanceReach);
            Assert.AreEqual(0.05f, result.Priors[Classifier.FindPriorIndex(result.Priors, Role.LeftFoot)].ExpectedHeightRatio);
            for (int i = 0; i < samples.Length; i++)
            {
                Assert.IsFalse(result.TryGetRole(i, out _));
                Assert.IsTrue(float.IsNaN(result.AssignedScore[i]));
                Assert.AreEqual(BasisConstellationAssignKind.None, result.AssignedKind[i]);
            }
        }

        [Test]
        public void ReservedPrediction_ReusesBuffersAcrossPoseLossAndRecovery()
        {
            const int connected = 40;
            var prediction = new TrackerCalibration.TrackerPrediction();
            prediction.EnsureCapacity(connected);
            var samples = prediction.Samples;
            var result = prediction.Result;
            var roles = result.AssignedRole;
            var scores = result.AssignedScore;
            var kinds = result.AssignedKind;
            var priors = result.Priors;
            for (int i = 0; i < connected; i++) samples[i] = Sample(1f); // out of reach
            samples[0] = Sample(-0.14f);
            samples[connected - 1] = Sample(0.14f);

            void Predict(int usable) => Classifier.ClassifyInto(samples, usable, default, default, 1f, null, result);
            Predict(connected);
            Assert.IsTrue(result.TryGetRole(connected - 1, out var foot) && foot == Role.RightFoot);
            Predict(1);
            Assert.IsFalse(result.TryGetRole(connected - 1, out _));
            Predict(0);
            Assert.AreEqual(0, result.AssignedCount);
            long before = System.GC.GetAllocatedBytesForCurrentThread();
            for (int frame = 0; frame < 32; frame++)
            {
                Predict(1);
                Predict(connected);
            }
            long allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0L, allocated);
            Assert.AreSame(roles, result.AssignedRole);
            Assert.AreSame(scores, result.AssignedScore);
            Assert.AreSame(kinds, result.AssignedKind);
            Assert.AreSame(priors, result.Priors);
            Assert.AreEqual(2, result.AssignedCount);
            Assert.IsTrue(result.TryGetRole(connected - 1, out foot) && foot == Role.RightFoot);

            var owned = Classifier.Classify(samples, 1, default, default, 1f, null);
            Assert.AreEqual(1, owned.AssignedRole.Length);
            Assert.AreEqual(1, owned.AssignedScore.Length);
            Assert.AreEqual(1, owned.AssignedKind.Length);
        }

        [Test]
        public void DuplicatePin_CannotFallThroughToHipsOrScoredPasses()
        {
            var first = Sample(-0.14f);
            var hips = Sample(0f, 0.55f);
            var right = Sample(0.14f);
            first.ForcedRole = hips.ForcedRole = right.ForcedRole = (int)Role.LeftFoot;
            var result = Classify(new[] { first, hips, right });
            CollectionAssert.AreEqual(new[] { (int)Role.LeftFoot, -1, -1 }, result.AssignedRole);
        }

        [Test]
        public void FeetAndToes_RetainTheirAssignments()
        {
            var result = Classify(new[] { Sample(-0.14f, 0.08f), Sample(0.14f, 0.08f),
                Sample(-0.14f, 0.02f, 0.12f), Sample(0.14f, 0.02f, 0.12f) });
            CollectionAssert.AreEqual(new[] { (int)Role.LeftFoot, (int)Role.RightFoot, (int)Role.LeftToes, (int)Role.RightToes }, result.AssignedRole);
            Assert.AreEqual(0.14f, result.StanceReach, 1e-5f);
        }

        [TestCase(0.02f, 0.08f, 0.08f)]
        [TestCase(0.01f, 0.03f, 0.02f)]
        public void Stance_MirroredPairPrefersFootMountOverToe(float leftHeight, float rightHeight, float footHeight)
        {
            var pair = new[] { Sample(-0.14f, leftHeight), Sample(0.14f, rightHeight) };
            Assert.AreEqual(0.14f, Classifier.EstimateStanceWidth(pair, pair.Length), 1e-5f);
            var priors = Classify(pair).Priors;
            Assert.AreEqual(footHeight, priors[Classifier.FindPriorIndex(priors, Role.LeftFoot)].ExpectedHeightRatio, 1e-5f);
        }

        [Test]
        public void Stance_IgnoresOriginAndCombinedReachButKeepsTheInsideBoundary()
        {
            var origin = Sample(-0.16f);
            origin.NearOrigin = true;
            var beyond = Sample(0.14f, depth: 0.79f);
            var inside = Sample(0.14f, depth: 0.78f);
            Assert.IsTrue(Classifier.IsOutOfReach(beyond));
            Assert.IsFalse(Classifier.IsOutOfReach(inside));
            var result = Classify(new[] { origin, beyond, Sample(-0.14f), inside }, r => r == Role.LeftFoot || r == Role.RightFoot);
            Assert.AreEqual(0.14f, result.StanceReach, 1e-5f);
            CollectionAssert.AreEqual(new[] { -1, -1, (int)Role.LeftFoot, (int)Role.RightFoot }, result.AssignedRole);
        }

        [TestCase(Role.RightFoot, 0.05f, 0.26f, false)]
        [TestCase(Role.RightToes, 0.02f, 0.26f, false)]
        [TestCase(Role.RightLowerLeg, 0.27f, 0.26f, false)]
        [TestCase(Role.RightFoot, 0.05f, 0.34f, true)]
        [TestCase(Role.RightLowerLeg, 0.27f, 0.34f, true)]
        public void ScoredLegPasses_RejectAnOtherwiseAcceptableFit(Role role, float height, float lateral, bool leftoverOnly)
        {
            var candidate = Sample(lateral, height);
            var result = Classify(new[] { candidate }, r => r == role);
            float score = Classifier.Score(candidate, result.Priors[Classifier.FindPriorIndex(result.Priors, role)]);
            Assert.IsTrue(Classifier.SideAllowed(candidate, role));
            Assert.Greater(score, Classifier.AcceptThreshold * Classifier.LeftoverThresholdScale);
            Assert.AreEqual(leftoverOnly, score <= Classifier.AcceptThreshold);
            Assert.IsFalse(result.TryGetRole(0, out _));
        }

        [Test]
        public void ExplicitPin_BypassesPlausibilityButCannotReviveAnInvalidSample()
        {
            var forced = Sample(0.55f, depth: 0.7f);
            forced.ForcedRole = (int)Role.LeftFoot;
            var origin = forced;
            origin.NearOrigin = true;
            var result = Classify(new[] { origin, forced });
            Assert.IsFalse(result.TryGetRole(0, out _));
            Assert.AreEqual((int)Role.LeftFoot, result.AssignedRole[1]);
            Assert.AreEqual(BasisConstellationAssignKind.Forced, result.AssignedKind[1]);
            Assert.AreEqual(Classifier.DefaultStanceRatio, result.StanceReach);
        }

        class TestInput : BasisInput
        {
            public bool CanPoll;
            public override void LateDoPollData() => Assert.IsTrue(CanPoll, "the guide must use the render poll");
            public override void ShowTrackedVisual() { }
            public override void PlayHaptic(float duration, float amplitude, float frequency) { }
            public override void PlaySoundEffect(string soundEffectName, float volume) { }
        }

        private static TestInput CreateInput(GameObject owner, Vector3 position, Quaternion rotation, Role? role = null)
        {
            var input = owner.AddComponent<TestInput>();
            input.UnscaledDeviceCoord.position = position;
            input.UnscaledDeviceCoord.rotation = rotation;
            if (role.HasValue)
            {
                typeof(BasisInput).GetField("trackedRole", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(input, role.Value);
                input.hasRoleAssigned = true;
            }
            return input;
        }

        [Test]
        public void DisabledPinAndMasterSwitch_ExcludeTrackersFromBothAutoAndGuide()
        {
            const string id = "test-disabled-foot-pin";
            var previousManager = BasisDeviceManagement.Instance;
            var master = BasisSettingsDefaults.EnableFBT;
            var left = BasisSettingsDefaults.FBIKLeftFootUseCalibration;
            var right = BasisSettingsDefaults.FBIKRightFootUseCalibration;
            bool oldMaster = master.RawValue, oldLeft = left.RawValue, oldRight = right.RawValue;
            var rig = new GameObject("tracker eligibility");
            rig.SetActive(false);
            try
            {
                BasisDeviceManagement.Instance = rig.AddComponent<BasisDeviceManagement>();
                var devices = BasisDeviceManagement.Instance.AllInputDevices;
                devices.Add(CreateInput(rig, Vector3.up * 1.7f, Quaternion.identity, Role.CenterEye));
                var tracker = CreateInput(rig, new Vector3(-0.2f, 0.08f, 0f), Quaternion.identity, Role.RightFoot);
                tracker.UniqueDeviceIdentifier = id;
                devices.Add(tracker);
                var links = new Dictionary<Role, BasisInput>();
                master.RawValue = left.RawValue = true;
                right.RawValue = false;

                // A previous binding may be reassigned, but an explicit pin cannot be.
                Assert.IsTrue(TrackerCalibration.HasFbTrackerCandidates());
                BasisCalibrationLockInVisualizer.PredictAssignments(devices, 1.7f, links);
                Assert.AreSame(tracker, links[Role.LeftFoot]);
                BasisTrackerRoleOverride.SetRuntimeOverride(id, Role.RightFoot);
                Assert.IsFalse(TrackerCalibration.HasFbTrackerCandidates());
                BasisCalibrationLockInVisualizer.PredictAssignments(devices, 1.7f, links);
                Assert.IsEmpty(links);
                right.RawValue = true;
                Assert.IsTrue(TrackerCalibration.HasFbTrackerCandidates());
                BasisCalibrationLockInVisualizer.PredictAssignments(devices, 1.7f, links);
                Assert.AreSame(tracker, links[Role.RightFoot]);
                master.RawValue = false;
                Assert.IsFalse(TrackerCalibration.HasFbTrackerCandidates());
                BasisCalibrationLockInVisualizer.PredictAssignments(devices, 1.7f, links);
                Assert.IsEmpty(links);
            }
            finally
            {
                BasisTrackerRoleOverride.ClearRuntimeOverride(id);
                master.RawValue = oldMaster;
                left.RawValue = oldLeft;
                right.RawValue = oldRight;
                BasisDeviceManagement.Instance = previousManager;
                Object.DestroyImmediate(rig);
            }
        }

        [Test]
        public void Calibration_ReportsRejectedTrackersWithoutShiftingScoredIndices()
        {
            var rig = new GameObject("tracker diagnostics");
            rig.SetActive(false);
            var master = BasisSettingsDefaults.EnableFBT;
            var left = BasisSettingsDefaults.FBIKLeftFootUseCalibration;
            bool oldMaster = master.RawValue, oldLeft = left.RawValue;
            try
            {
                master.RawValue = left.RawValue = true;
                var head = CreateInput(rig, Vector3.up * 1.7f, Quaternion.Euler(90f, 0f, 0f), Role.CenterEye);
                var missing = CreateInput(rig, Vector3.zero, Quaternion.identity);
                var lost = CreateInput(rig, Vector3.up, Quaternion.identity);
                missing.UniqueDeviceIdentifier = "";
                lost.UniqueDeviceIdentifier = "lost tracker";
                lost.PoseLost = true;
                var foot = CreateInput(rig, new Vector3(-0.2f, 0.08f, 0f), Quaternion.identity);
                var hand = CreateInput(rig, new Vector3(2f, 1.5f, 0f), Quaternion.identity, Role.RightHand);
                var devices = new[] { head, missing, lost, foot, hand };
                foreach (var input in devices) input.CanPoll = true;
                var prediction = new TrackerCalibration.TrackerPrediction();
                Assert.IsTrue(TrackerCalibration.TryPredictTrackers(devices, 1.7f, prediction, poll: true));
                Assert.AreEqual(Classifier.DefaultArmReachRatio, prediction.Result.ArmReach);
                Assert.AreEqual(1, prediction.Inputs.Count);
                Assert.AreSame(foot, prediction.Inputs[0]);
                Assert.IsTrue(prediction.Result.TryGetRole(0, out var role));
                Assert.AreEqual(Role.LeftFoot, role);
                var snapshots = new List<TrackerCalibration.ConstellationDebug.DebugSample>();
                TrackerCalibration.CaptureSampleSnapshots(prediction, snapshots);
                Assert.AreEqual(3, snapshots.Count);
                Assert.AreEqual("(unknown)", snapshots[0].DeviceId);
                Assert.AreEqual("(unknown)", snapshots[1].DeviceId);
                Assert.AreEqual("lost tracker", snapshots[2].DeviceId);
                Assert.IsFalse(snapshots[0].Stale);
                Assert.IsTrue(snapshots[1].Stale && snapshots[1].NearOrigin);
                Assert.IsTrue(snapshots[2].Stale && !snapshots[2].NearOrigin);
            }
            finally
            {
                master.RawValue = oldMaster;
                left.RawValue = oldLeft;
                Object.DestroyImmediate(rig);
            }
        }

        [Test]
        public void Guide_UsesClassifierInHeadFrameWithoutPollingOrChangingRoles()
        {
            var devices = new List<BasisInput>();
            var links = new Dictionary<Role, BasisInput>();
            var facing = Quaternion.Euler(0f, 90f, 0f);
            var origin = new Vector3(1f, 0.7f, -1f);
            const float eye = 1.7f;
            var master = BasisSettingsDefaults.EnableFBT;
            var leftFoot = BasisSettingsDefaults.FBIKLeftFootUseCalibration;
            var rightFoot = BasisSettingsDefaults.FBIKRightFootUseCalibration;
            var leftToes = BasisSettingsDefaults.FBIKLeftToeUseCalibration;
            var tolerance = BasisSettingsDefaults.CalibrationTolerance;
            bool previous = master.RawValue, previousLeft = leftFoot.RawValue;
            bool previousRight = rightFoot.RawValue, previousToes = leftToes.RawValue;
            float previousTolerance = tolerance.RawValue;
            BasisInput Input(Vector3 position, Role? role = null)
            {
                var go = new GameObject("calibration test");
                go.SetActive(false); // no runtime tracking lifecycle in edit mode
                var input = CreateInput(go, position, facing, role);
                devices.Add(input);
                return input;
            }

            try
            {
                master.RawValue = leftFoot.RawValue = rightFoot.RawValue = leftToes.RawValue = true;
                tolerance.RawValue = 1f;
                var head = Input(origin + Vector3.up * eye, Role.CenterEye);
                // The higher left tracker is forward, so the final toe swap reverses
                // the greedy choice. The world transforms themselves are all at zero.
                var samples = new[] { Sample(-0.12f, depth: 0.12f), Sample(0.12f), Sample(0.52f), Sample(-0.12f, 0.02f) };
                var left = Input(origin + facing * new Vector3(-0.12f, 0.05f, 0.12f) * eye, Role.RightFoot);
                left.HasControl = true; // a destructive collection would try to release this binding
                var right = Input(origin + facing * new Vector3(0.12f, 0.05f, 0f) * eye);
                Input(origin + facing * new Vector3(0.52f, 0.05f, 0f) * eye);
                Input(origin + facing * new Vector3(-0.12f, 0.02f, 0f) * eye);
                var stale = Input(origin + Vector3.up * (eye * 0.55f), Role.Hips);
                stale.PoseLost = true;
                var missing = Input(Vector3.right * 0.001f);
                Assert.IsFalse(missing.HasUsableCalibrationPose);
                Assert.IsFalse(stale.HasUsableCalibrationPose);

                var expected = Classify(samples, BasisSettingsDefaults.IsRoleEnabledForCalibration);
                BasisCalibrationLockInVisualizer.PredictAssignments(devices, eye, links);
                Assert.AreEqual(3, expected.AssignedCount);
                Assert.AreEqual(BasisConstellationAssignKind.ToeSwap, expected.AssignedKind[0]);
                Assert.AreEqual(expected.AssignedCount, links.Count);
                for (int i = 0; i < samples.Length; i++)
                {
                    if (expected.TryGetRole(i, out var role)) Assert.AreSame(devices[i + 1], links[role]);
                }
                Assert.IsTrue(left.TryGetRole(out var oldRole) && oldRole == Role.RightFoot);
                Assert.IsFalse(right.TryGetRole(out _));
                Assert.IsTrue(stale.TryGetRole(out oldRole) && oldRole == Role.Hips);

                leftToes.RawValue = false;
                BasisCalibrationLockInVisualizer.PredictAssignments(devices, eye, links);
                Assert.IsFalse(links.ContainsKey(Role.LeftToes));
                Assert.AreSame(left, links[Role.LeftFoot]);

                right.PoseLost = true;
                BasisCalibrationLockInVisualizer.PredictAssignments(devices, eye, links);
                Assert.IsFalse(links.ContainsKey(Role.RightFoot));
                long before = System.GC.GetAllocatedBytesForCurrentThread();
                for (int frame = 0; frame < 100; frame++)
                {
                    right.PoseLost = (frame & 1) == 0;
                    BasisCalibrationLockInVisualizer.PredictAssignments(devices, eye, links);
                }
                long allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;
                Assert.AreEqual(0L, allocated, "Reacquiring a tracker should reuse the guide buffers");
                Assert.AreSame(right, links[Role.RightFoot]);

                master.RawValue = false;
                BasisCalibrationLockInVisualizer.PredictAssignments(devices, eye, links);
                Assert.IsEmpty(links);
                master.RawValue = true;
                head.PoseLost = true;
                BasisCalibrationLockInVisualizer.PredictAssignments(devices, eye, links);
                Assert.IsEmpty(links);
            }
            finally
            {
                master.RawValue = previous;
                leftFoot.RawValue = previousLeft;
                rightFoot.RawValue = previousRight;
                leftToes.RawValue = previousToes;
                tolerance.RawValue = previousTolerance;
                foreach (BasisInput device in devices) Object.DestroyImmediate(device.gameObject);
            }
        }
    }
}
