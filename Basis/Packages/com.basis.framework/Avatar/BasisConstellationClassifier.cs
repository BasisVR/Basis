using Basis.Scripts.TransformBinders.BoneControl;
using UnityEngine;

namespace Basis.Scripts.Avatar
{
    /// <summary>
    /// Pure, side-effect-free constellation classifier: the tracker→role matching math
    /// extracted out of <see cref="BasisAvatarIKStageCalibration"/> so it can be driven by
    /// synthetic data (the editor Tracker Placement Sweep) as well as by live devices. It
    /// takes a set of trackers described only by their body-relative height/lateral ratios and
    /// returns a role per tracker — no avatar lookup, no device mutation, no settings reads.
    /// The live calibration builds these samples from real devices, calls Classify, then applies
    /// the returned roles; the sweep generates them from body archetypes and checks the result.
    /// </summary>
    public readonly struct BasisConstellationPrior
    {
        public readonly BasisBoneTrackedRole Role;
        public readonly float ExpectedHeightRatio;
        public readonly float ExpectedLateralRatio;
        public readonly float HeightSigma;
        public readonly float LateralSigma;

        public BasisConstellationPrior(BasisBoneTrackedRole role, float h, float lat, float hSigma, float latSigma)
        {
            Role = role;
            ExpectedHeightRatio = h;
            ExpectedLateralRatio = lat;
            HeightSigma = hSigma;
            LateralSigma = latSigma;
        }
    }

    /// <summary>One tracker described purely by its position in the player's T-pose body frame.</summary>
    public struct BasisConstellationSample
    {
        public float HeightRatio;   // y / eyeHeight: 0 ≈ floor, 1 ≈ HMD
        public float LateralRatio;  // signed x / eyeHeight: +x = body's right
        public float DepthLocal;    // body-local z in meters (forward+), used only by the toe-forward swap
        public float DepthRatio;    // body-local z / eyeHeight, used to reject trackers too far from the body
        public bool NearOrigin;     // device polled at ≈ origin — excluded from scoring
        public int ForcedRole;      // -1 = none; otherwise (int)BasisBoneTrackedRole, a user override that bypasses scoring
    }

    /// <summary>A known hand-controller pose (body-relative ratios). Re-centers the elbow prior.</summary>
    public struct BasisConstellationHand
    {
        public bool Present;
        public float HeightRatio;
        public float LateralRatio;

        public static readonly BasisConstellationHand None = new BasisConstellationHand { Present = false };
    }

    public class BasisConstellationResult
    {
        public int[] AssignedRole;                       // per sample: -1 or (int)BasisBoneTrackedRole
        public float[] AssignedScore;                    // per sample: assigned score (+inf for forced), NaN if unassigned
        public BasisConstellationAssignKind[] AssignedKind;
        public BasisConstellationPrior[] Priors = new BasisConstellationPrior[BasisConstellationClassifier.PriorCount];
        public float ArmReach;
        public float StanceReach;
        public int AssignedCount;

        internal void EnsureCapacity(int capacity)
        {
            if (AssignedRole != null && AssignedRole.Length >= capacity) return;
            AssignedRole = new int[capacity];
            AssignedScore = new float[capacity];
            AssignedKind = new BasisConstellationAssignKind[capacity];
        }

        public bool TryGetRole(int sampleIndex, out BasisBoneTrackedRole role)
        {
            int r = AssignedRole[sampleIndex];
            if (r < 0) { role = BasisBoneTrackedRole.CenterEye; return false; }
            role = (BasisBoneTrackedRole)r;
            return true;
        }
    }

    public static class BasisConstellationClassifier
    {
        internal const int PriorCount = 12;
        // -9 ≈ a combined 3-sigma fit. A tracker that can't beat this against any role is
        // left unassigned rather than forced into a bad slot.
        public const float AcceptThreshold = -9f;
        public const float ArmHeightFloor = 0.65f;
        public const float ArmLateralFloor = 0.20f;
        // Half arm-span as a fraction of eye height for a typical adult — used as a fallback
        // when no arm-height tracker is present to measure the player's own reach.
        public const float DefaultArmReachRatio = 0.55f;
        public const float ToeForwardEpsilon = 0.02f;
        // Where the elbow prior sits along the hand→shoulder line. 0.5 = true midpoint.
        public const float ElbowShoulderBlend = 0.5f;
        // Floor on the re-centered elbow's lateral magnitude, in units of its own lateral
        // sigma, so the region's inner edge can't cross the body midline onto the other arm.
        public const float ElbowMidlineSigmaGuard = 3.0f;
        // Leg lateral priors scale with measured stance the way arm priors scale with reach.
        public const float DefaultStanceRatio = 0.10f;
        // T-pose heuristics in eye-height units, independent of the tolerance slider. Allow
        // twice the neutral half-stance for measurement and some extra room for leg mounts.
        public const float MaxStanceRatio = 2f * DefaultStanceRatio;
        public const float MaxLegLateralRatio = MaxStanceRatio + 0.05f;
        // Consider trackers within this distance of the floor for stance measurement.
        public const float FootHeightCeiling = 0.18f;
        public const float StanceLateralFloor = 0.03f;
        public const float FootHeightMin = 0.0f;
        public const float FootHeightMax = 0.16f;
        public const float ToeBelowFoot = 0.03f;
        // Leftover pass accepts fits up to this multiple of the main threshold (−9 → −15.3, ≈3.9σ).
        public const float LeftoverThresholdScale = 1.7f;
        // A tracker more than this far (eye-height ratio) onto the wrong side of the midline can't
        // take a side-specific role — kills cross-side limb binds when noise pulls a tracker inward.
        public const float MidlineGuardRatio = 0.02f;
        // Foot-mount height re-center uses only samples at/above this ratio, so floor-hugging toe
        // trackers don't drag the foot prior down into the toe band (keeps foot/toe discriminable).
        public const float FootBandFloor = 0.035f;
        public const float MaxHorizontalReachRatio = 0.8f;

        public static bool IsOutOfReach(in BasisConstellationSample s) => IsOutOfReach(s.LateralRatio, s.DepthRatio);

        public static bool IsOutOfReach(float lateral, float depth) =>
            lateral * lateral + depth * depth > MaxHorizontalReachRatio * MaxHorizontalReachRatio;

        static bool Ignored(in BasisConstellationSample s) => s.NearOrigin || IsOutOfReach(s);

        /// <summary>
        /// Classifies the given samples into roles. <paramref name="roleEnabled"/> is consulted
        /// for toe capacity and scored roles. A valid explicit pin bypasses side, reach, leg
        /// and score gates. Live callers filter disabled pins before classification. Pins never
        /// make an otherwise ignored sample eligible to measure priors.
        /// </summary>
        public static BasisConstellationResult Classify(
            BasisConstellationSample[] samples, int count,
            BasisConstellationHand leftHand, BasisConstellationHand rightHand,
            float tolerance,
            System.Func<BasisBoneTrackedRole, bool> roleEnabled)
        {
            var result = new BasisConstellationResult();
            ClassifyInto(samples, count, leftHand, rightHand, tolerance, roleEnabled, result);
            return result;
        }

        // The guide can reuse its output between predictions. Public Classify callers
        // still own independent results, including when they retain them for a sweep.
        internal static void ClassifyInto(
            BasisConstellationSample[] samples, int count,
            BasisConstellationHand leftHand, BasisConstellationHand rightHand,
            float tolerance, System.Func<BasisBoneTrackedRole, bool> roleEnabled,
            BasisConstellationResult result)
        {
            result.EnsureCapacity(count);
            result.AssignedCount = 0;
            // Clear the spare slots too so a dropped tracker's old assignment cannot leak out.
            int slots = result.AssignedRole.Length;
            for (int i = 0; i < slots; i++)
            {
                result.AssignedRole[i] = -1;
                result.AssignedScore[i] = float.NaN;
                result.AssignedKind[i] = BasisConstellationAssignKind.None;
            }

            float armReach = EstimateArmReach(samples, count, leftHand, rightHand);
            // Enabled toes raise the capacity one at a time. Availability alone is no
            // evidence that the wearer actually has toe trackers.
            int capacity = 2;
            if (roleEnabled == null || roleEnabled(BasisBoneTrackedRole.LeftToes)) capacity++;
            if (roleEnabled == null || roleEnabled(BasisBoneTrackedRole.RightToes)) capacity++;
            float stanceReach = EstimateStanceWidth(samples, count, capacity, out float? footHeight);
            result.ArmReach = armReach;
            result.StanceReach = stanceReach;

            // Full recentered prior set (matches the snapshot the live visualizer captures
            // before the enabled-toggle filter).
            var priors = BuildPriors(armReach, stanceReach, tolerance, result.Priors);
            if (footHeight.HasValue) ApplyMeasuredFootHeightPriors(priors, footHeight.Value);
            ApplyElbowMidpointPriors(priors, samples, count, leftHand, rightHand);
            result.Priors = priors;

            // A disabled role cannot be scored and its dependants needn't wait for it.
            // Marking it used handles both without copying or resizing the prior array.
            int priorCount = priors.Length;
            System.Span<bool> roleUsed = stackalloc bool[priorCount];
            bool anyEnabled = false;
            for (int i = 0; i < priorCount; i++)
            {
                roleUsed[i] = roleEnabled != null && !roleEnabled(priors[i].Role);
                anyEnabled |= !roleUsed[i];
            }
            if (!anyEnabled || count == 0) return;

            int assignedCount = 0;

            assignedCount += ApplyForcedRoleOverrides(samples, count, priors, roleUsed, result);
            assignedCount += AssignHipsFirst(samples, count, priors, roleUsed, result);

            assignedCount += AssignScored(samples, count, priors, roleUsed, result, leftoverPass: false);
            assignedCount += AssignScored(samples, count, priors, roleUsed, result, leftoverPass: true);

            ApplyToeForwardConstraint(samples, count, BasisBoneTrackedRole.LeftFoot, BasisBoneTrackedRole.LeftToes, result);
            ApplyToeForwardConstraint(samples, count, BasisBoneTrackedRole.RightFoot, BasisBoneTrackedRole.RightToes, result);

            result.AssignedCount = assignedCount;
        }

        public static float Score(in BasisConstellationSample sample, in BasisConstellationPrior prior)
        {
            float dh = (sample.HeightRatio - prior.ExpectedHeightRatio) / prior.HeightSigma;
            float dl = (sample.LateralRatio - prior.ExpectedLateralRatio) / prior.LateralSigma;
            return -(dh * dh + dl * dl);
        }

        // A tracker measured clearly on one side of the midline can't take the opposite side's
        // role — prevents cross-side limb binds when noise pulls a tracker toward the center.
        // Centerline roles (Hips/Chest) are unconstrained; forced overrides bypass this entirely.
        public static bool SideAllowed(in BasisConstellationSample sample, BasisBoneTrackedRole role)
        {
            int side = role.SideSign();
            if (side == 0) return true;
            if (side < 0 && sample.LateralRatio > MidlineGuardRatio) return false;
            if (side > 0 && sample.LateralRatio < -MidlineGuardRatio) return false;
            return true;
        }

        private static bool IsPlausibleForRole(in BasisConstellationSample sample, BasisBoneTrackedRole role)
        {
            if (!SideAllowed(sample, role)) return false;
            switch (role)
            {
                case BasisBoneTrackedRole.LeftFoot:
                case BasisBoneTrackedRole.RightFoot:
                case BasisBoneTrackedRole.LeftToes:
                case BasisBoneTrackedRole.RightToes:
                case BasisBoneTrackedRole.LeftLowerLeg:
                case BasisBoneTrackedRole.RightLowerLeg:
                    return Mathf.Abs(sample.LateralRatio) <= MaxLegLateralRatio;
                default:
                    return true;
            }
        }

        /// <summary>
        /// Heights are fractions of player eye height. Lateral is signed — negative is the body's
        /// left. Every sigma is multiplied by toleranceScale (the user-facing "calibration
        /// tolerance" knob, 1 = stock). Leg lateral tracks measured stance; arm lateral tracks
        /// measured reach, so the same priors work for kids and tall adults.
        /// </summary>
        public static BasisConstellationPrior[] BuildPriors(float armReach, float stanceReach, float toleranceScale)
            => BuildPriors(armReach, stanceReach, toleranceScale, null);

        private static BasisConstellationPrior[] BuildPriors(float armReach, float stanceReach, float toleranceScale, BasisConstellationPrior[] priors)
        {
            if (priors == null || priors.Length != PriorCount) priors = new BasisConstellationPrior[PriorCount];
            int index = 0;
            void Add(BasisBoneTrackedRole role, float height, float lateral, float heightSigma, float lateralSigma)
            {
                priors[index++] = new BasisConstellationPrior(role, height, lateral, heightSigma * toleranceScale, lateralSigma * toleranceScale);
            }
            void AddPair(BasisBoneTrackedRole left, BasisBoneTrackedRole right, float height, float lateral, float heightSigma, float lateralSigma)
            {
                Add(left, height, -lateral, heightSigma, lateralSigma);
                Add(right, height, lateral, heightSigma, lateralSigma);
            }

            // Preserve prior order for tie-breaking. Each pair mirrors across the midline.
            Add(BasisBoneTrackedRole.Hips, 0.55f, 0f, 0.10f, 0.10f);
            Add(BasisBoneTrackedRole.Chest, 0.78f, 0f, 0.08f, 0.10f);

            float legSigma = Mathf.Max(stanceReach * 0.7f, 0.07f);
            AddPair(BasisBoneTrackedRole.LeftToes, BasisBoneTrackedRole.RightToes, 0.02f, stanceReach, 0.04f, legSigma);
            AddPair(BasisBoneTrackedRole.LeftFoot, BasisBoneTrackedRole.RightFoot, 0.05f, stanceReach, 0.08f, legSigma);
            AddPair(BasisBoneTrackedRole.LeftLowerLeg, BasisBoneTrackedRole.RightLowerLeg, 0.27f, stanceReach, 0.10f, legSigma);

            AddPair(BasisBoneTrackedRole.LeftShoulder, BasisBoneTrackedRole.RightShoulder, 0.88f, armReach * 0.30f, 0.08f, armReach * 0.08f);
            AddPair(BasisBoneTrackedRole.LeftLowerArm, BasisBoneTrackedRole.RightLowerArm, 0.88f, armReach * 0.65f, 0.10f, armReach * 0.12f);
            return priors;
        }

        /// <summary>
        /// Largest absolute lateral ratio among arm-height trackers, or a typical-adult fallback.
        /// Adapts shoulder/elbow priors to the player's actual arm length.
        /// </summary>
        public static float EstimateArmReach(BasisConstellationSample[] samples, int count, BasisConstellationHand leftHand, BasisConstellationHand rightHand)
        {
            float maxAbs = 0f;
            for (int i = 0; i < count; i++)
            {
                BasisConstellationSample s = samples[i];
                if (Ignored(s)) continue;
                if (s.HeightRatio < ArmHeightFloor) continue;
                float lAbs = Mathf.Abs(s.LateralRatio);
                if (lAbs < ArmLateralFloor) continue;
                if (lAbs > maxAbs) maxAbs = lAbs;
            }
            // The hand controllers are pinned and are the true outermost arm point. Including them
            // sizes the shoulder/elbow priors to real arm length instead of the (inboard) elbow
            // tracker — otherwise the shoulder prior stays too tight and shoulders drop out.
            if (leftHand.Present) maxAbs = Mathf.Max(maxAbs, Mathf.Abs(leftHand.LateralRatio));
            if (rightHand.Present) maxAbs = Mathf.Max(maxAbs, Mathf.Abs(rightHand.LateralRatio));
            return maxAbs > ArmLateralFloor ? maxAbs : DefaultArmReachRatio;
        }

        // With no rig information, assume feet only.
        public static float EstimateStanceWidth(BasisConstellationSample[] samples, int count)
            => EstimateStanceWidth(samples, count, 2, out _);

        // Use the closest mirrored pair for both stance and mount height. This
        // limits the influence of extra inboard or outboard pucks within capacity.
        private static float EstimateStanceWidth(BasisConstellationSample[] samples, int count, int capacity, out float? footHeight)
        {
            footHeight = null;
            int lowCount = 0;
            System.Span<int> low = stackalloc int[4]; // two feet and at most two toes
            int limit = Mathf.Min(capacity, low.Length);
            for (int i = 0; i < count; i++)
            {
                var s = samples[i];
                if (Ignored(s) || Mathf.Abs(s.HeightRatio) > FootHeightCeiling) continue;
                // Count before lateral filtering. Even a low sample inside the cap
                // makes an over-capacity set ambiguous.
                if (lowCount >= limit) return DefaultStanceRatio;
                low[lowCount++] = i;
            }

            float stance = DefaultStanceRatio;
            float bestMismatch = float.PositiveInfinity;
            int bestFootCount = -1;
            for (int i = 0; i < lowCount; i++)
            {
                var left = samples[low[i]];
                if (left.LateralRatio > -StanceLateralFloor || left.LateralRatio < -MaxStanceRatio) continue;
                for (int j = 0; j < lowCount; j++)
                {
                    var right = samples[low[j]];
                    if (right.LateralRatio < StanceLateralFloor || right.LateralRatio > MaxStanceRatio) continue;
                    // Prefer foot-band mounts over low toes, then the closest mirror
                    // across the body's midline in the classifier's ratio frame.
                    int feet = (left.HeightRatio >= FootBandFloor ? 1 : 0) + (right.HeightRatio >= FootBandFloor ? 1 : 0);
                    float mismatch = Mathf.Abs(left.LateralRatio + right.LateralRatio) + Mathf.Abs(left.HeightRatio - right.HeightRatio);
                    if (feet < bestFootCount || (feet == bestFootCount && mismatch >= bestMismatch)) continue;
                    bestFootCount = feet;
                    bestMismatch = mismatch;
                    stance = (right.LateralRatio - left.LateralRatio) * 0.5f;
                    float height = feet == 1 ? Mathf.Max(left.HeightRatio, right.HeightRatio) : (left.HeightRatio + right.HeightRatio) * 0.5f;
                    footHeight = Mathf.Clamp(height, FootHeightMin, FootHeightMax);
                }
            }
            return stance;
        }

        private static void ApplyMeasuredFootHeightPriors(BasisConstellationPrior[] priors, float footH)
        {
            float toeH = Mathf.Max(footH - ToeBelowFoot, 0f);

            SetPriorHeight(priors, BasisBoneTrackedRole.LeftFoot, footH);
            SetPriorHeight(priors, BasisBoneTrackedRole.RightFoot, footH);
            SetPriorHeight(priors, BasisBoneTrackedRole.LeftToes, toeH);
            SetPriorHeight(priors, BasisBoneTrackedRole.RightToes, toeH);
        }

        private static void SetPriorHeight(BasisConstellationPrior[] priors, BasisBoneTrackedRole role, float newHeight)
        {
            int idx = FindPriorIndex(priors, role);
            if (idx < 0) return;
            priors[idx] = new BasisConstellationPrior(role, newHeight, priors[idx].ExpectedLateralRatio, priors[idx].HeightSigma, priors[idx].LateralSigma);
        }

        /// <summary>
        /// Overrides the LeftLowerArm / RightLowerArm prior centers with the midpoint between
        /// that side's hand controller and shoulder. No-ops per side when that hand isn't present.
        /// </summary>
        private static void ApplyElbowMidpointPriors(BasisConstellationPrior[] priors, BasisConstellationSample[] samples, int count, BasisConstellationHand leftHand, BasisConstellationHand rightHand)
        {
            ApplyElbowMidpointForSide(priors, samples, count, leftHand, BasisBoneTrackedRole.LeftShoulder, BasisBoneTrackedRole.LeftLowerArm, sideSign: -1);
            ApplyElbowMidpointForSide(priors, samples, count, rightHand, BasisBoneTrackedRole.RightShoulder, BasisBoneTrackedRole.RightLowerArm, sideSign: +1);
        }

        private static void ApplyElbowMidpointForSide(
            BasisConstellationPrior[] priors,
            BasisConstellationSample[] samples, int count,
            BasisConstellationHand hand,
            BasisBoneTrackedRole shoulderRole,
            BasisBoneTrackedRole lowerArmRole,
            int sideSign)
        {
            int elbowIdx = FindPriorIndex(priors, lowerArmRole);
            if (elbowIdx < 0) return;

            if (!hand.Present)
            {
                // No usable hand pose this side. The static center sits at armReach×0.65, but
                // armReach is by construction the outermost arm-height tracker — i.e. the elbow
                // itself — so re-center on the measured outermost same-side arm tracker instead.
                if (TryGetOutermostArmSampleLateral(samples, count, sideSign, out float measuredLat))
                {
                    float latSigmaFallback = priors[elbowIdx].LateralSigma;
                    float minMagFallback = ElbowMidlineSigmaGuard * latSigmaFallback;
                    float clampedFallback = sideSign < 0 ? Mathf.Min(measuredLat, -minMagFallback) : Mathf.Max(measuredLat, minMagFallback);
                    priors[elbowIdx] = new BasisConstellationPrior(
                        lowerArmRole,
                        priors[elbowIdx].ExpectedHeightRatio,
                        clampedFallback,
                        priors[elbowIdx].HeightSigma,
                        latSigmaFallback);
                }
                return;
            }

            float shoulderHeight, shoulderLateral;
            int shoulderIdx = FindPriorIndex(priors, shoulderRole);
            if (shoulderIdx >= 0)
            {
                shoulderHeight = priors[shoulderIdx].ExpectedHeightRatio;
                shoulderLateral = priors[shoulderIdx].ExpectedLateralRatio;
            }
            else
            {
                shoulderHeight = priors[elbowIdx].ExpectedHeightRatio;
                shoulderLateral = priors[elbowIdx].ExpectedLateralRatio;
            }

            float t = ElbowShoulderBlend;
            float elbowHeight = Mathf.Lerp(shoulderHeight, hand.HeightRatio, t);
            float elbowLateral = Mathf.Lerp(shoulderLateral, hand.LateralRatio, t);

            float latSigma = priors[elbowIdx].LateralSigma;
            float minMag = ElbowMidlineSigmaGuard * latSigma;
            float clampedLateral = sideSign < 0 ? Mathf.Min(elbowLateral, -minMag) : Mathf.Max(elbowLateral, minMag);

            priors[elbowIdx] = new BasisConstellationPrior(
                lowerArmRole,
                elbowHeight,
                clampedLateral,
                priors[elbowIdx].HeightSigma,
                latSigma);
        }

        /// <summary>Largest-|lateral| arm-height sample on the requested side. Returns false when this side has no arm-height tracker.</summary>
        private static bool TryGetOutermostArmSampleLateral(BasisConstellationSample[] samples, int count, int sideSign, out float lateral)
        {
            lateral = 0f;
            float bestAbs = 0f;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                BasisConstellationSample s = samples[i];
                if (Ignored(s)) continue;
                if (s.HeightRatio < ArmHeightFloor) continue;
                if (sideSign < 0 && s.LateralRatio >= 0f) continue;
                if (sideSign > 0 && s.LateralRatio <= 0f) continue;
                float a = Mathf.Abs(s.LateralRatio);
                if (a > bestAbs)
                {
                    bestAbs = a;
                    lateral = s.LateralRatio;
                    found = true;
                }
            }
            return found;
        }

        public static int FindPriorIndex(BasisConstellationPrior[] priors, BasisBoneTrackedRole role)
        {
            int count = priors.Length;
            for (int i = 0; i < count; i++)
            {
                if (priors[i].Role == role) return i;
            }
            return -1;
        }

        // Disabled prerequisites are marked used before scoring starts.
        private static bool IsRolePreconditionMet(BasisConstellationPrior[] priors, System.ReadOnlySpan<bool> roleUsed, BasisBoneTrackedRole dependsOn)
        {
            int index = FindPriorIndex(priors, dependsOn);
            return index < 0 || roleUsed[index];
        }

        private static bool IsAssignmentAllowed(BasisBoneTrackedRole role, BasisConstellationPrior[] priors, System.ReadOnlySpan<bool> roleUsed, bool leftoverPass)
        {
            if (role == BasisBoneTrackedRole.LeftToes && !IsRolePreconditionMet(priors, roleUsed, BasisBoneTrackedRole.LeftFoot)) return false;
            if (role == BasisBoneTrackedRole.RightToes && !IsRolePreconditionMet(priors, roleUsed, BasisBoneTrackedRole.RightFoot)) return false;

            if (leftoverPass) return true;

            if (role == BasisBoneTrackedRole.Chest && !IsRolePreconditionMet(priors, roleUsed, BasisBoneTrackedRole.Hips)) return false;
            if (role == BasisBoneTrackedRole.LeftLowerLeg && !IsRolePreconditionMet(priors, roleUsed, BasisBoneTrackedRole.LeftFoot)) return false;
            if (role == BasisBoneTrackedRole.RightLowerLeg && !IsRolePreconditionMet(priors, roleUsed, BasisBoneTrackedRole.RightFoot)) return false;
            if (role == BasisBoneTrackedRole.LeftShoulder && !IsRolePreconditionMet(priors, roleUsed, BasisBoneTrackedRole.LeftLowerArm)) return false;
            if (role == BasisBoneTrackedRole.RightShoulder && !IsRolePreconditionMet(priors, roleUsed, BasisBoneTrackedRole.RightLowerArm)) return false;
            return true;
        }

        private static int ApplyForcedRoleOverrides(BasisConstellationSample[] samples, int count, BasisConstellationPrior[] priors, System.Span<bool> roleUsed, BasisConstellationResult result)
        {
            int forced = 0;
            for (int s = 0; s < count; s++)
            {
                if (samples[s].NearOrigin) continue;
                if (samples[s].ForcedRole < 0) continue;

                var forcedRole = (BasisBoneTrackedRole)samples[s].ForcedRole;
                int roleIdx = FindPriorIndex(priors, forcedRole);

                // Role already taken by an earlier override (checked against the result itself so
                // off-list roles are covered too — roleUsed only tracks the prior list).
                bool roleTaken = false;
                for (int p = 0; p < s; p++)
                {
                    if (result.AssignedRole[p] == (int)forcedRole) { roleTaken = true; break; }
                }
                if (roleTaken) continue;

                // roleIdx < 0 means the role is off-list; honor the override anyway
                // and just skip the roleUsed bookkeeping (the classifier wasn't going to pick it).
                Assign(result, s, forcedRole, float.PositiveInfinity, BasisConstellationAssignKind.Forced);
                if (roleIdx >= 0) roleUsed[roleIdx] = true;
                forced++;
            }
            return forced;
        }

        // A duplicate pin remains reserved even if the first tracker already claimed its role.
        private static bool CanScore(in BasisConstellationSample sample, int assignedRole) =>
            assignedRole < 0 && sample.ForcedRole < 0 && !Ignored(sample);

        private static int AssignHipsFirst(BasisConstellationSample[] samples, int count, BasisConstellationPrior[] priors, System.Span<bool> roleUsed, BasisConstellationResult result)
        {
            int hipsIdx = FindPriorIndex(priors, BasisBoneTrackedRole.Hips);
            if (hipsIdx < 0 || roleUsed[hipsIdx]) return 0;

            float bestScore = AcceptThreshold;
            int bestSampleIdx = -1;
            for (int s = 0; s < count; s++)
            {
                if (!CanScore(samples[s], result.AssignedRole[s])) continue;
                float score = Score(samples[s], priors[hipsIdx]);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestSampleIdx = s;
                }
            }
            if (bestSampleIdx < 0) return 0;

            Assign(result, bestSampleIdx, BasisBoneTrackedRole.Hips, bestScore, BasisConstellationAssignKind.HipsFirst);
            roleUsed[hipsIdx] = true;
            return 1;
        }

        // Each pass takes the best remaining sample/role pair until none clear its threshold.
        private static int AssignScored(BasisConstellationSample[] samples, int count, BasisConstellationPrior[] priors,
            System.Span<bool> roleUsed, BasisConstellationResult result, bool leftoverPass)
        {
            float threshold = leftoverPass ? AcceptThreshold * LeftoverThresholdScale : AcceptThreshold;
            var kind = leftoverPass ? BasisConstellationAssignKind.Leftover : BasisConstellationAssignKind.Greedy;
            int priorCount = priors.Length;
            int assigned = 0;
            while (true)
            {
                float bestScore = threshold;
                int bestSampleIdx = -1;
                int bestRoleIdx = -1;
                for (int s = 0; s < count; s++)
                {
                    if (!CanScore(samples[s], result.AssignedRole[s])) continue;
                    for (int r = 0; r < priorCount; r++)
                    {
                        if (roleUsed[r]) continue;
                        if (!IsAssignmentAllowed(priors[r].Role, priors, roleUsed, leftoverPass)) continue;
                        if (!IsPlausibleForRole(samples[s], priors[r].Role)) continue;
                        float score = Score(samples[s], priors[r]);
                        if (score > bestScore)
                        {
                            bestScore = score;
                            bestSampleIdx = s;
                            bestRoleIdx = r;
                        }
                    }
                }
                if (bestSampleIdx < 0) break;

                Assign(result, bestSampleIdx, priors[bestRoleIdx].Role, bestScore, kind);
                roleUsed[bestRoleIdx] = true;
                assigned++;
            }
            return assigned;
        }

        private static void ApplyToeForwardConstraint(BasisConstellationSample[] samples, int count, BasisBoneTrackedRole footRole, BasisBoneTrackedRole toeRole, BasisConstellationResult result)
        {
            int footIdx = -1, toesIdx = -1;
            for (int i = 0; i < count; i++)
            {
                if (result.AssignedRole[i] == (int)footRole) footIdx = i;
                else if (result.AssignedRole[i] == (int)toeRole) toesIdx = i;
            }
            if (footIdx < 0 || toesIdx < 0) return;

            // Forced overrides bypass every heuristic — never un-do a user's explicit pin.
            if (result.AssignedKind[footIdx] == BasisConstellationAssignKind.Forced ||
                result.AssignedKind[toesIdx] == BasisConstellationAssignKind.Forced) return;

            float footZ = samples[footIdx].DepthLocal;
            float toesZ = samples[toesIdx].DepthLocal;
            if (footZ <= toesZ + ToeForwardEpsilon) return;

            result.AssignedRole[footIdx] = (int)toeRole;
            result.AssignedKind[footIdx] = BasisConstellationAssignKind.ToeSwap;
            result.AssignedRole[toesIdx] = (int)footRole;
            result.AssignedKind[toesIdx] = BasisConstellationAssignKind.ToeSwap;
        }

        private static void Assign(BasisConstellationResult result, int sampleIdx, BasisBoneTrackedRole role, float score, BasisConstellationAssignKind kind)
        {
            result.AssignedRole[sampleIdx] = (int)role;
            result.AssignedScore[sampleIdx] = score;
            result.AssignedKind[sampleIdx] = kind;
        }
    }
}
