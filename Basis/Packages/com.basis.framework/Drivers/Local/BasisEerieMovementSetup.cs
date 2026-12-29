using Basis.IK;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Common;
using Basis.Scripts.Drivers;
using Unity.Collections;
using UnityEngine;
namespace Basis.Scripts.Drivers
{
    public static class BasisEerieMovementSetup
    {
        public static float AppliedAvatarScale()
        {
            BasisLocalAvatarDriver driver = BasisLocalPlayer.Instance != null ? BasisLocalPlayer.Instance.LocalAvatarDriver : null;
            float scale = driver != null && driver.ScaleAvatarModification != null ? driver.ScaleAvatarModification.ApplyScale : 1f;
            return float.IsNaN(scale) || float.IsInfinity(scale) || scale <= 0f ? 1f : scale;
        }
        public static void SetDefaultValues(ref BasisEerieMovement job)
        {

            job.offsetRotationHead = job.offsetRotationLeftFoot = job.offsetRotationRightFoot = Quaternion.identity;
            job.offsetRotationLeftHand = job.offsetRotationRightHand = Quaternion.identity;
            job.tposeLeftLowerArmTwistBind = job.tposeLeftLowerArmChildBind = Quaternion.identity;
            job.tposeRightLowerArmTwistBind = job.tposeRightLowerArmChildBind = Quaternion.identity;
            job.tposeLeftUpperArmTwistBind = job.tposeLeftUpperArmChildBind = Quaternion.identity;
            job.tposeRightUpperArmTwistBind = job.tposeRightUpperArmChildBind = Quaternion.identity;
            job.tposeArmFitScale = job.tposeTorsoFitScale = 1f;

            job.playerUp = Vector3.up;

            job.minHeadSpineHeight = 0f;
            job.chainChestIdx = -1;

            job.targetPositionHips = Vector3.zero;
            job.targetRotationHips = Quaternion.identity;
            job.offsetRotationHips = Quaternion.identity;

            job.leftDrivenTargetRot = job.rightDrivenTargetRot = Quaternion.identity;

            job.elbowHintRotationOnly = Basis.BasisUI.BasisSettingsDefaults.FBIKElbowHintRotationOnly.RawValue;
            job.lockHips = Basis.BasisUI.BasisSettingsDefaults.FBIKLockHips.RawValue;
            job.lockBoth = Basis.BasisUI.BasisSettingsDefaults.FBIKLockBoth.RawValue;

            job.shoulderSolveEnabled = Basis.BasisUI.BasisSettingsDefaults.FBIKShoulderSolveEnabled.RawValue;
            job.shoulderElevationFactor = Basis.BasisUI.BasisSettingsDefaults.FBIKShoulderElevation.RawValue;
            job.shoulderProtractionFactor = Basis.BasisUI.BasisSettingsDefaults.FBIKShoulderProtraction.RawValue;
            job.shoulderTrackerBlendTime = Basis.BasisUI.BasisSettingsDefaults.FBIKShoulderTrackerBlend.RawValue;
            job.armSwivelSmoothTimeLeft = Basis.BasisUI.BasisSettingsDefaults.FBIKLeftArmSwivelSmoothTime.RawValue;
            job.armSwivelSmoothTimeRight = Basis.BasisUI.BasisSettingsDefaults.FBIKRightArmSwivelSmoothTime.RawValue;
            job.armSwivelMaxRateDeg = Basis.BasisUI.BasisSettingsDefaults.FBIKArmSwivelMaxRate.RawValue;
            job.elbowReachSoftness = Basis.BasisUI.BasisSettingsDefaults.FBIKElbowReachSoftness.RawValue;
            job.kneeReachSoftness = Basis.BasisUI.BasisSettingsDefaults.FBIKKneeReachSoftness.RawValue;

            job.moveBodyBackWhenCrouching = Basis.BasisUI.BasisSettingsDefaults.FBIKMoveBodyBackWhenCrouching.RawValue;
            job.crouchDepth = 0f;
            job.standingHeadHeight = 0f;

            job.slotPositions.Length = BasisEerieMovement.Count;
            job.slotRotations.Length = BasisEerieMovement.Count;
            job.slotOffsets.Length = BasisEerieMovement.Count;
            job.slotWeights.Length = BasisEerieMovement.Count;
            job.slotBlends.Length = BasisEerieMovement.Count;
            for (int i = 0; i < BasisEerieMovement.Count; i++)
            {
                job.slotPositions[i] = Vector3.zero;
                job.slotRotations[i] = Quaternion.identity;
                job.slotOffsets[i] = Quaternion.identity;
                job.slotWeights[i] = false;
                job.slotBlends[i] = 1f;
            }
        }
        private static Quaternion BindLocal(Transform parent, Transform bone)
        {
            if (parent == null || bone == null)
            {
                return Quaternion.identity;
            }

            return Quaternion.Inverse(parent.rotation) * bone.rotation;
        }
        public static void Create(ref BasisEerieMovement job, BasisPoseSkeleton skeleton, BasisTransformMapping Mapping)
        {
            job.handleHips = skeleton.Bind(Mapping.Hips);
            job.handleChest = skeleton.Bind(Mapping.chest);
            job.handleNeck = skeleton.Bind(Mapping.neck);
            job.handleHead = skeleton.Bind(Mapping.head);
            job.handleLeftUpperLeg = skeleton.Bind(Mapping.LeftUpperLeg);
            job.handleLeftLowerLeg = skeleton.Bind(Mapping.LeftLowerLeg);
            job.handleLeftFoot = skeleton.Bind(Mapping.leftFoot);
            job.handleRightUpperLeg = skeleton.Bind(Mapping.RightUpperLeg);
            job.handleRightLowerLeg = skeleton.Bind(Mapping.RightLowerLeg);
            job.handleRightFoot = skeleton.Bind(Mapping.rightFoot);
            job.handleLeftToe = skeleton.Bind(Mapping.leftToe);
            job.handleRightToe = skeleton.Bind(Mapping.rightToe);
            job.handleLeftUpperArm = skeleton.Bind(Mapping.leftUpperArm);
            job.handleLeftLowerArm = skeleton.Bind(Mapping.leftLowerArm);
            job.handleLeftHand = skeleton.Bind(Mapping.leftHand);
            job.handleRightUpperArm = skeleton.Bind(Mapping.RightUpperArm);
            job.handleRightLowerArm = skeleton.Bind(Mapping.RightLowerArm);
            job.handleRightHand = skeleton.Bind(Mapping.rightHand);
            job.handleLeftUpperArmTwist = skeleton.Bind(Mapping.leftUpperArmTwist);
            job.handleLeftLowerArmTwist = skeleton.Bind(Mapping.leftLowerArmTwist);
            job.handleRightUpperArmTwist = skeleton.Bind(Mapping.RightUpperArmTwist);
            job.handleRightLowerArmTwist = skeleton.Bind(Mapping.RightLowerArmTwist);
            job.handleSpine = skeleton.Bind(Mapping.spine);
            job.handleUpperChest = skeleton.Bind(Mapping.Upperchest);
            job.handleLeftShoulder = skeleton.Bind(Mapping.leftShoulder);
            job.handleRightShoulder = skeleton.Bind(Mapping.RightShoulder);


            float fallbackArmLength = 0.6f * BasisHeightDriver.AvatarToDefaultRatioScaledWithAvatarScale;
            job.tposeShoulderToHandLeft = (Mapping.leftShoulder != null && Mapping.leftHand != null) ? Vector3.Distance(Mapping.leftShoulder.position, Mapping.leftHand.position) : fallbackArmLength;
            job.tposeShoulderToHandRight = (Mapping.RightShoulder != null && Mapping.rightHand != null) ? Vector3.Distance(Mapping.RightShoulder.position, Mapping.rightHand.position) : fallbackArmLength;
            job.tposeClavicleLenLeft = (Mapping.leftShoulder != null && Mapping.leftUpperArm != null) ? Vector3.Distance(Mapping.leftShoulder.position, Mapping.leftUpperArm.position) : 0f;
            job.tposeClavicleLenRight = (Mapping.RightShoulder != null && Mapping.RightUpperArm != null) ? Vector3.Distance(Mapping.RightShoulder.position, Mapping.RightUpperArm.position) : 0f;
            job.tposeShoulderToElbowLeft = (Mapping.leftShoulder != null && Mapping.leftLowerArm != null) ? Vector3.Distance(Mapping.leftShoulder.position, Mapping.leftLowerArm.position) : 0f;
            job.tposeShoulderToElbowRight = (Mapping.RightShoulder != null && Mapping.RightLowerArm != null) ? Vector3.Distance(Mapping.RightShoulder.position, Mapping.RightLowerArm.position) : 0f;

            // In T-pose the back of the hand faces the avatar's up. Store that in hand-bone space so it works whatever the bone's axes are.
            Vector3 avatarUp = (Mapping.head != null && Mapping.Hips != null) ? (Mapping.head.position - Mapping.Hips.position).normalized : Vector3.up;
            if (avatarUp.sqrMagnitude < 0.5f) avatarUp = Vector3.up;
            job.tposeLeftHandBackLocal = Mapping.leftHand != null ? Quaternion.Inverse(Mapping.leftHand.rotation) * avatarUp : Vector3.zero;
            job.tposeRightHandBackLocal = Mapping.rightHand != null ? Quaternion.Inverse(Mapping.rightHand.rotation) * avatarUp : Vector3.zero;

            job.tposeLeftLowerArmTwistBind = BindLocal(Mapping.leftLowerArm, Mapping.leftLowerArmTwist);
            job.tposeLeftLowerArmChildBind = BindLocal(Mapping.leftLowerArm, Mapping.leftHand);
            job.tposeRightLowerArmTwistBind = BindLocal(Mapping.RightLowerArm, Mapping.RightLowerArmTwist);
            job.tposeRightLowerArmChildBind = BindLocal(Mapping.RightLowerArm, Mapping.rightHand);
            job.tposeLeftUpperArmTwistBind = BindLocal(Mapping.leftUpperArm, Mapping.leftUpperArmTwist);
            job.tposeLeftUpperArmChildBind = BindLocal(Mapping.leftUpperArm, Mapping.leftLowerArm);
            job.tposeRightUpperArmTwistBind = BindLocal(Mapping.RightUpperArm, Mapping.RightUpperArmTwist);
            job.tposeRightUpperArmChildBind = BindLocal(Mapping.RightUpperArm, Mapping.RightLowerArm);

            GenerateHeadToSpine(ref job, skeleton, Mapping);
            job.tposeArmFitScale = job.tposeTorsoFitScale = 1f;
            job.armState = new NativeArray<BasisArmState>(BasisEerieMovement.armCount, Allocator.Persistent);
            job.legState = new NativeArray<BasisLegSlotState>(2, Allocator.Persistent);
            job.legDiagnostics = new NativeArray<BasisLegDiagnostics>(2, Allocator.Persistent);
            job.solvedPositions = new NativeArray<Vector3>(BasisEerieMovement.Count, Allocator.Persistent);
            job.solvedRotations = new NativeArray<Quaternion>(BasisEerieMovement.Count, Allocator.Persistent);
            job.unoverriddenPositions = new NativeArray<Vector3>(BasisEerieMovement.Count, Allocator.Persistent);
            job.unoverriddenRotations = new NativeArray<Quaternion>(BasisEerieMovement.Count, Allocator.Persistent);
            job.unoverriddenArmState = new NativeArray<BasisArmState>(BasisEerieMovement.armCount, Allocator.Persistent);
            job.anchorCachePositions = new NativeArray<Vector3>(BasisEerieMovement.Count, Allocator.Persistent);
            job.anchorCacheRotations = new NativeArray<Quaternion>(BasisEerieMovement.Count, Allocator.Persistent);
            // Raliv initialization reads the bound pose just like SpineTest.Awake.
            // The stream must be assigned before that cache is built.
            job.poseStream = skeleton.Stream;
            job.InitalizeRalivSpineIK();
            BasisEeriePlanner.Bind(ref job);
        }
        public static void GenerateHeadToSpine(ref BasisEerieMovement job, BasisPoseSkeleton skeleton, BasisTransformMapping Mapping)
        {

            Transform[] candidates = { Mapping.head, Mapping.neck, Mapping.Upperchest, Mapping.chest, Mapping.spine, Mapping.Hips };
            bool solvable = Mapping.head != null && Mapping.spine != null && Mapping.Hips != null;
            int presentCount = 0;
            if (solvable)
            {
                for (int i = 0; i < candidates.Length; i++)
                {
                    if (candidates[i] != null)
                    {
                        presentCount++;
                    }
                }
            }
            Transform[] HeadToSpine = new Transform[presentCount];
            int write = 0;
            job.chainChestIdx = -1;
            for (int i = 0; write < presentCount && i < candidates.Length; i++)
            {
                if (candidates[i] == null)
                {
                    continue;
                }
                if (Mapping.chest != null && candidates[i] == Mapping.chest)
                {
                    job.chainChestIdx = write;
                }
                HeadToSpine[write++] = candidates[i];
            }
            int SpineToHeadLength = HeadToSpine.Length;
            int torsoTopHeadFirst = System.Array.IndexOf(HeadToSpine, BasisBodyFitApply.TorsoTop(Mapping));
            job.chainTorsoTopIdx = torsoTopHeadFirst >= 0 ? SpineToHeadLength - 1 - torsoTopHeadFirst : 0;
            job.chainHeadToSpine = new NativeArray<BasisBoneHandle>(SpineToHeadLength, Allocator.Persistent);

            for (int i = 0; i < SpineToHeadLength; i++)
            {
                job.chainHeadToSpine[i] = skeleton.Bind(HeadToSpine[i]);
            }
            job.tposeBakeScale = AppliedAvatarScale();
        }
    }
}
