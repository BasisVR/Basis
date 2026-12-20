using System.Collections.Generic;
using Basis.Scripts.Avatar;
using NUnit.Framework;
using UnityEngine;
using Role = Basis.Scripts.TransformBinders.BoneControl.BasisBoneTrackedRole;
using Classifier = Basis.Scripts.Avatar.BasisConstellationClassifier;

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
    }
}
