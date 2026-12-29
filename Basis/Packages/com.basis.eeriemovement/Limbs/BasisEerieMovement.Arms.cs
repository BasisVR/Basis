using Basis.Scripts.Common;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
namespace Basis.IK
{
    public partial struct BasisEerieMovement
    {
        public const int armLeft = 0, armRight = 1, armCount = 2;
        // Twist bone strength: 1 = each twist bone takes a share equal to its position along the bone (even roll gradient).
        const float armTwistBoneStrength = 1f;
        BasisSwivelFrame BuildArmFrame()
        {
            if (plan.hasBodyRight && plan.torsoTo.IsBound)
            {
                BasisBoneHandle from = plan.hasHips ? handleHips : plan.torsoFrom;
                BasisSwivelFrame f = BasisSwivelHintCore.BuildFrame(poseStream.GetPosition(handleLeftUpperArm), poseStream.GetPosition(handleRightUpperArm), poseStream.GetPosition(from), poseStream.GetPosition(plan.torsoTo));
                if (f.Valid) return f;
            }
            BasisSwivelFrame fallback = default;
            Vector3 right = targetRotationHead * Vector3.right;
            right -= playerUp * Vector3.Dot(right, playerUp);
            if (right.sqrMagnitude < sqrEpsilon) return fallback;
            fallback.Up = playerUp;
            fallback.Right = right.normalized;
            fallback.Forward = Vector3.Cross(fallback.Right, fallback.Up);
            fallback.Valid = true;
            return fallback;
        }
        void SolveShoulderPass()
        {
            if (!plan.hasLeftShoulder && !plan.hasRightShoulder)
            {
                return;
            }
            BasisSwivelFrame frame = BuildArmFrame();
            SolveShoulder(armLeft, frame);
            SolveShoulder(armRight, frame);
        }
        void SolveShoulder(int slot, in BasisSwivelFrame frame)
        {
            bool isLeft = slot == armLeft;
            if (!(isLeft ? plan.hasLeftShoulder : plan.hasRightShoulder))
            {
                return;
            }
            BasisEerieShoulderMode mode = isLeft ? plan.leftShoulder : plan.rightShoulder;
            BasisEerieArmPlan arm = isLeft ? plan.leftArm : plan.rightArm;
            BasisBoneHandle shoulder = isLeft ? handleLeftShoulder : handleRightShoulder, upperArm = isLeft ? handleLeftUpperArm : handleRightUpperArm;
            BasisArmState scratch = default;
            ref BasisArmState state = ref (plan.hasArmState ? ref Ref(armState, slot) : ref scratch);
            state.ShoulderPosed = false;
            bool tracked = mode == BasisEerieShoulderMode.Tracker, rhythm = shoulderSolveEnabled && frame.Valid && arm.solve;
            float weight = tracked ? (isLeft ? plan.leftShoulderWeight : plan.rightShoulderWeight) : 0f;
            float blend = plan.hasArmState ? BasisShoulderBlendCore.Step(state.ShoulderBlend, weight, poseStream.deltaTime, shoulderTrackerBlendTime) : weight;
            state.ShoulderBlend = blend;
            if (!tracked && blend <= 0f)
            {
                state.ShoulderHeld = false;
                if (!rhythm)
                {
                    return;
                }
            }
            Quaternion origRot = poseStream.GetRotation(shoulder), fallback = origRot;
            if (rhythm && SolveShoulderRhythm(isLeft, shoulder, upperArm, frame, out Quaternion solved))
            {
                fallback = arm.weight < 1f ? Quaternion.Slerp(origRot, solved, arm.weight) : solved;
            }
            poseStream.GetParentWorld(shoulder.Index, out _, out quaternion parentWorld, out _);
            Quaternion parentRot = parentWorld;
            if (tracked)
            {
                state.ShoulderHold = Quaternion.Inverse(parentRot) * BasisQuaternionExt.NormalizeSafe((isLeft ? targetRotationLeftShoulder : targetRotationRightShoulder) * (isLeft ? offsetRotationLeftShoulder : offsetRotationRightShoulder));
                state.ShoulderHeld = true;
            }
            poseStream.SetRotation(shoulder, state.ShoulderHeld ? BasisShoulderBlendCore.Blend(fallback, parentRot * state.ShoulderHold, blend) : fallback);
            state.ShoulderPosed = true;
        }
        bool SolveShoulderRhythm(bool isLeft, BasisBoneHandle shoulder, BasisBoneHandle upperArm, in BasisSwivelFrame frame, out Quaternion solved)
        {
            poseStream.ResetToRest(shoulder);
            BasisShoulderSolveInput input = default;
            input.ShoulderPos = poseStream.GetPosition(shoulder);
            input.UpperArmPos = poseStream.GetPosition(upperArm);
            input.HandTargetPos = isLeft ? targetPositionLeftHand : targetPositionRightHand;
            input.ArmLength = isLeft ? tposeShoulderToHandLeft - tposeClavicleLenLeft : tposeShoulderToHandRight - tposeClavicleLenRight;
            input.TorsoUp = frame.Up;
            input.TorsoForward = frame.Forward;
            input.TorsoOut = isLeft ? -frame.Right : frame.Right;
            input.ElevationFactor = shoulderElevationFactor;
            input.ProtractionFactor = shoulderProtractionFactor;
            input.HasElbow = (isLeft ? plan.leftArm : plan.rightArm).trackerHint;
            input.ElbowPos = isLeft ? hintPositionLeftHand : hintPositionRightHand;
            input.UpperArmLength = isLeft ? tposeShoulderToElbowLeft - tposeClavicleLenLeft : tposeShoulderToElbowRight - tposeClavicleLenRight;
            Quaternion handRot = isLeft ? targetRotationLeftHand * offsetRotationLeftHand : targetRotationRightHand * offsetRotationRightHand;
            input.HandBack = handRot * (isLeft ? tposeLeftHandBackLocal : tposeRightHandBackLocal);
            BasisShoulderSolveCore.Solve(input, out BasisShoulderSolveResult result);
            solved = result.Delta * poseStream.GetRotation(shoulder);
            return result.Apply;
        }
        void SolveArmPass()
        {
            BasisSwivelFrame frame = BuildArmFrame();
            SolveArm(armLeft, frame);
            SolveArm(armRight, frame);
        }
        public void SolveHand(bool isLeft) => SolveArm(isLeft ? armLeft : armRight, BuildArmFrame());
        public void SolveArm(int slot, in BasisSwivelFrame frame)
        {
            bool isLeft = slot == armLeft;
            BasisEerieArmPlan arm = isLeft ? plan.leftArm : plan.rightArm;
            if (!arm.solve || !frame.Valid)
            {
                return;
            }
            BasisBoneHandle root = isLeft ? handleLeftUpperArm : handleRightUpperArm, mid = isLeft ? handleLeftLowerArm : handleRightLowerArm, tip = isLeft ? handleLeftHand : handleRightHand;
            ResetToRest(root, mid, tip);
            poseStream.GetPositionAndRotation(handleChest, out Vector3 chest, out _);
            poseStream.GetPositionAndRotation(root, out Vector3 shoulder, out Quaternion restRootRot);
            poseStream.GetPositionAndRotation(mid, out Vector3 elbow, out Quaternion restMidRot);
            poseStream.GetPositionAndRotation(tip, out Vector3 hand, out Quaternion restTipRot);
            BasisArmSolveInput input = default;
            input.Chest = chest;
            input.Shoulder = shoulder;
            input.RestElbow = elbow;
            input.RestHand = hand;
            input.RestHandRotation = restTipRot;
            input.RestMidRotation = restMidRot;
            input.TargetPosition = isLeft ? targetPositionLeftHand : targetPositionRightHand;
            input.TargetRotation = (isLeft ? targetRotationLeftHand : targetRotationRightHand) * (isLeft ? offsetRotationLeftHand : offsetRotationRightHand);
            input.HasHead = plan.hasHead;
            input.HeadPosition = plan.hasHead ? poseStream.GetPosition(handleHead) : Vector3.zero;
            input.TorsoUp = frame.Up;
            input.TorsoForward = frame.Forward;
            input.TorsoOut = isLeft ? -frame.Right : frame.Right;
            input.IsLeft = isLeft;
            input.HasTrackerHint = arm.trackerHint;
            input.HintPosition = isLeft ? hintPositionLeftHand : hintPositionRightHand;
            input.HasHintRotation = arm.hintRoll;
            input.HintRotationOnly = elbowHintRotationOnly;
            input.HintRotation = isLeft ? hintRotationLeftHand : hintRotationRightHand;
            input.Dt = poseStream.deltaTime;
            input.SmoothTime = isLeft ? armSwivelSmoothTimeLeft : armSwivelSmoothTimeRight;
            input.MaxRateDeg = armSwivelMaxRateDeg;
            input.ReachSoftness = elbowReachSoftness;
            BasisArmState scratch = default;
            ref BasisArmState state = ref (plan.hasArmState ? ref Ref(armState, slot) : ref scratch);
            BasisArmSolveCore.Solve(input, ref state, out BasisArmSolveResult result);
            if (!result.Valid)
            {
                return;
            }
            BasisArmSolveCore.Pose(input, result, restRootRot, restMidRot, ref state, out Quaternion upperRot, out Quaternion lowerRot, out float forearmRollDeg);
            if (state.ShoulderPosed)
            {
                state.ShoulderPosed = false;
                ShareUpperRollWithShoulder(isLeft ? handleLeftShoulder : handleRightShoulder, shoulder, result.Elbow, state.UpperRollDeg * (1f - state.ShoulderBlend));
            }
            // A tracked hand is a hard endpoint. The tracking weight gates whether
            // this pass runs; once active, blending these rotations would pull a
            // reachable hand away from its controller before the final override.
            poseStream.SetRotation(root, upperRot);
            poseStream.SetRotation(mid, lowerRot);
            if (arm.upperTwist) ApplyArmTwist(isLeft ? handleLeftUpperArmTwist : handleRightUpperArmTwist, root, mid, armTwistBoneStrength, isLeft ? tposeLeftUpperArmChildBind : tposeRightUpperArmChildBind, isLeft ? tposeLeftUpperArmTwistBind : tposeRightUpperArmTwistBind);
            ApplyForearmRoll(mid, tip, forearmRollDeg);
            poseStream.SetRotation(tip, input.TargetRotation);
            if (arm.lowerTwist) ApplyArmTwist(isLeft ? handleLeftLowerArmTwist : handleRightLowerArmTwist, mid, tip, armTwistBoneStrength, isLeft ? tposeLeftLowerArmChildBind : tposeRightLowerArmChildBind, isLeft ? tposeLeftLowerArmTwistBind : tposeRightLowerArmTwistBind);
        }
        void ApplyArmTwist(BasisBoneHandle twist, BasisBoneHandle parent, BasisBoneHandle child, float fraction, Quaternion childBind, Quaternion twistBind)
        {
            poseStream.GetPositionAndRotation(parent, out Vector3 parentPos, out Quaternion parentRot);
            poseStream.GetPositionAndRotation(child, out Vector3 childPos, out Quaternion childRot);
            float share = BasisTwistSolveCore.SegmentPositionFraction(parentPos, childPos, poseStream.GetPosition(twist)) * fraction;
            if (BasisTwistSolveCore.Solve(parentRot, childRot, childPos - parentPos, share, childBind, twistBind, out Quaternion twistWorld, out _, out _))
            {
                poseStream.SetRotation(twist, twistWorld);
            }
        }
        void ShareUpperRollWithShoulder(BasisBoneHandle clavicle, Vector3 upperArmPos, Vector3 elbowPos, float upperRollDeg)
        {
            poseStream.GetPositionAndRotation(clavicle, out Vector3 clavPos, out Quaternion clavRot);
            Vector3 axis = upperArmPos - clavPos, upperDir = elbowPos - upperArmPos;
            if (axis.sqrMagnitude < sqrEpsilon || upperDir.sqrMagnitude < sqrEpsilon)
            {
                return;
            }
            axis.Normalize();
            float alignment = Mathf.Max(0f, Vector3.Dot(axis, upperDir.normalized));
            float rollDeg = Mathf.Clamp(upperRollDeg * BasisArmSolveCore.ShoulderUpperRollShare * alignment, -BasisArmSolveCore.ShoulderUpperRollMaxDeg, BasisArmSolveCore.ShoulderUpperRollMaxDeg);
            if (rollDeg < 0.001f && rollDeg > -0.001f)
            {
                return;
            }
            poseStream.SetRotation(clavicle, Quaternion.AngleAxis(rollDeg, axis) * clavRot);
        }
        void ApplyForearmRoll(BasisBoneHandle mid, BasisBoneHandle tip, float rollDeg)
        {
            if (rollDeg < 0.001f && rollDeg > -0.001f)
            {
                return;
            }
            Vector3 axis = poseStream.GetPosition(tip) - poseStream.GetPosition(mid);
            if (axis.sqrMagnitude < sqrEpsilon)
            {
                return;
            }
            poseStream.SetRotation(mid, Quaternion.AngleAxis(rollDeg, axis.normalized) * poseStream.GetRotation(mid));
        }
    }
}
