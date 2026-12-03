/*

MIT License

Copyright (c) 2026 Raliv and Gator Dragon Games

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.

*/

using Basis.IK;
using Unity.Collections;
using UnityEngine;
public class RalivIKSpine
{

    // Spine data struct requiring all transforms to represent bones of nonzero length from the previous
    public struct SpineData
    {
        public Vector3 hipTargetPosition;
        public Quaternion hipTargetRotation;
        public Vector3 chestTargetPosition;
        public Quaternion chestTargetRotation;
        public Vector3 headTargetPosition;
        public Quaternion headTargetRotation;
        public FixedList512Bytes<Vector3> positions;
        public FixedList512Bytes<Quaternion> rotations;
        public FixedList512Bytes<Vector3> restPositions;
        public FixedList512Bytes<Quaternion> restRotations;
        public float length;
        public FixedList512Bytes<float> t;
        public Vector3 chestForward;
        public float chestHintWeight;
        public int chestIndex;
        public bool clampHipDistance;
        public float hipPositionFollow; // How much the solve may move the hips away from their target position (0 = pinned, 1 = free)
        public float hipRotationFollow; // How much the solve may tilt the hips away from their target rotation (0 = pinned, 1 = free)
        public float headFollow; // How much the bones between hips and head take on the head's rotated rest shape
        public bool evenCurve;
        public float neckLook;
        public FixedList512Bytes<Vector3> targetSpinePositions;
        public FixedList512Bytes<Vector3> hipTargetAlignedSpinePositions;
        public FixedList512Bytes<Vector3> headTargetAlignedSpinePositions;
    }
    public const int iterations = 10;
    public const int curveIterations = 6;
    public const float curveNeckLook = 0.35f;
    public const float curveMaxStep = 90f;
    public const float curveTolerance = 0.01f;
    public const float chestMaxOffset = 0.2f;
    public const float chestHorizontalWeight = 0.8f;
    public const float chestBendFadeStart = 20f;
    public const float chestBendFadeEnd = 60f;
    public static void SolveSpine(ref SpineData spineData)
    {

        // Skipped when the virtual spine has pinned the hips below the head; they're already at rest distance.
        if (spineData.clampHipDistance)
        {
            float hipHeadRestDistance = Vector3.Magnitude(spineData.restPositions[^1] - spineData.restPositions[0]);
            Vector3 headToHip = spineData.hipTargetPosition - spineData.headTargetPosition;
            headToHip = headToHip.normalized * hipHeadRestDistance;
            spineData.hipTargetPosition = Vector3.Lerp(spineData.hipTargetPosition, spineData.headTargetPosition + headToHip, 0.5f);
        }

        if (spineData.chestHintWeight > 0f)
        {
            ClampChestTargetToReach(ref spineData);
        }

        Quaternion hipRotationOffset = spineData.hipTargetRotation * Quaternion.Inverse(spineData.restRotations[0]);
        Quaternion headRotationOffset = spineData.headTargetRotation * Quaternion.Inverse(spineData.restRotations[^1]);

        if (spineData.evenCurve)
        {
            BuildEvenCurve(ref spineData, hipRotationOffset, headRotationOffset);
            if (spineData.chestHintWeight > 0f)
            {
                LimitChestTargetToCurve(ref spineData, hipRotationOffset);
            }
        }
        else
        {
            BuildBlendedTargets(ref spineData);
        }

        if (spineData.evenCurve && spineData.chestHintWeight <= 0f)
        {
            spineData.positions = spineData.targetSpinePositions;
            for (var index = 0; index < spineData.positions.Length - 1; index++)
            {
                spineData.rotations[index] = spineData.rotations[index] * spineData.restRotations[index];
            }
        }
        else
        {
            SolveSoftFabrik(ref spineData);
            RebuildRotations(ref spineData, hipRotationOffset, headRotationOffset);
        }
        spineData.rotations[^1] = spineData.headTargetRotation;

        var chestRotate = 0f;
        if (spineData.chestHintWeight > 0f)
        {
            var worldSpaceChestTargetForwardVector = spineData.chestTargetRotation * spineData.chestForward;
            var worldSpaceChestForwardVector = spineData.rotations[2] * spineData.chestForward;
            var worldSpaceChestDownBoneVector = spineData.positions[3] - spineData.positions[2];
            worldSpaceChestTargetForwardVector = Vector3.ProjectOnPlane(worldSpaceChestTargetForwardVector, worldSpaceChestDownBoneVector.normalized);
            worldSpaceChestForwardVector = Vector3.ProjectOnPlane(worldSpaceChestForwardVector, worldSpaceChestDownBoneVector.normalized);
            // Debug.DrawLine(spineData.chestTargetPosition,
            // spineData.chestTargetPosition + worldSpaceChestTargetForwardVector, Color.red);
            //   Debug.DrawLine(spineData.positions[2], spineData.positions[2] + worldSpaceChestForwardVector, Color.blue);
            var chestFromTo = SafeFromToRotation(worldSpaceChestForwardVector.normalized, worldSpaceChestTargetForwardVector.normalized);
            chestFromTo.ToAngleAxis(out var chestFromToAngle, out var chestFromToAxis);
            if (Vector3.Dot(chestFromToAxis.normalized, worldSpaceChestDownBoneVector.normalized) < 0f)
            {
                chestFromToAngle = -chestFromToAngle;
            }

            if (chestFromToAngle > 180f)
            {
                chestFromToAngle -= 360f;
            }

            if (chestFromToAngle < -180f)
            {
                chestFromToAngle += 360f;
            }

            chestRotate = chestFromToAngle;
        }

        if (spineData.chestHintWeight > 0f)
        {
            for (var index = 0; index < spineData.positions.Length - 1; index++)
            {
                if (index < spineData.positions.Length - 1)
                {
                    var w = 0f;
                    if (index == 1)
                    {
                        w = spineData.chestHintWeight * 0.5f;
                    }
                    if (index == 2)
                    {
                        w = spineData.chestHintWeight * 1f;
                    }
                    if (index == 3)
                    {
                        w = spineData.chestHintWeight * 0.5f;
                    }
                    var downBone = spineData.positions[index + 1] - spineData.positions[index];
                    spineData.rotations[index] = Quaternion.AngleAxis(chestRotate * w, downBone.normalized) * spineData.rotations[index];
                }
            }
        }

        var headPinCorrection = spineData.headTargetPosition - spineData.positions[^1];
        for (var index = 0; index < spineData.positions.Length; index++)
        {
            spineData.positions[index] += index == 0 ? headPinCorrection * spineData.hipPositionFollow : headPinCorrection;
        }

        static void BuildBlendedTargets(ref SpineData spineData)
        {
            for (int index = 0; index < spineData.headTargetAlignedSpinePositions.Length; index++)
            {
                if (index == spineData.headTargetAlignedSpinePositions.Length - 1)
                {
                    spineData.headTargetAlignedSpinePositions[index] = spineData.headTargetPosition;
                    continue;
                }
                var headSpacePosition = spineData.restPositions[index] - spineData.restPositions[^1];
                headSpacePosition = Quaternion.Inverse(spineData.restRotations[^1]) * headSpacePosition;
                spineData.headTargetAlignedSpinePositions[index] = spineData.headTargetRotation * headSpacePosition + spineData.headTargetPosition;
            }

            for (int index = 0; index < spineData.hipTargetAlignedSpinePositions.Length; index++)
            {
                if (index == 0)
                {
                    spineData.hipTargetAlignedSpinePositions[index] = spineData.hipTargetPosition;
                    continue;
                }
                var hipSpacePosition = spineData.restPositions[index] - spineData.restPositions[0];
                hipSpacePosition = Quaternion.Inverse(spineData.restRotations[0]) * hipSpacePosition;
                spineData.hipTargetAlignedSpinePositions[index] = spineData.hipTargetRotation * hipSpacePosition + spineData.hipTargetPosition;
                //  Debug.DrawLine(hipTargetAlignedSpinePositions[index - 1], hipTargetAlignedSpinePositions[index], Color.white);
                // Debug.DrawLine(headTargetAlignedSpinePositions[index - 1], headTargetAlignedSpinePositions[index], Color.cyan);
            }


            for (int index = 0; index < spineData.targetSpinePositions.Length; index++)
            {
                float follow = index > 0 && index < spineData.targetSpinePositions.Length - 1 ? spineData.headFollow : 1f;
                spineData.targetSpinePositions[index] = Vector3.Lerp(spineData.hipTargetAlignedSpinePositions[index], spineData.headTargetAlignedSpinePositions[index], spineData.t[index] * follow);
            }
        }

        static void SolveSoftFabrik(ref SpineData spineData)
        {
            // SOFT FABRIK
            for (int iteration = 0; iteration < iterations; iteration++)
            {
                var lengthConstraint = (float)iteration / iterations;
                var curveConstraint = 1f - lengthConstraint;
                for (int index = 0; index < spineData.positions.Length; index++)
                {
                    spineData.positions[index] = Vector3.Lerp(spineData.positions[index], spineData.targetSpinePositions[index], curveConstraint);
                }
                var spineOffset = spineData.chestTargetPosition - spineData.positions[2];
                spineOffset *= spineData.chestHintWeight * curveConstraint;
                spineData.positions[2] += spineOffset;
                spineData.positions[3] += spineOffset * 0.5f;
                for (int index = spineData.positions.Length - 2; index >= 0; index--)
                {
                    var targetIndex = index + 1;
                    var targetOffset = spineData.positions[index] - spineData.positions[targetIndex];
                    var boneLength = Vector3.Magnitude(spineData.restPositions[targetIndex] - spineData.restPositions[index]);
                    targetOffset = targetOffset.normalized * boneLength;
                    var targetPosition = spineData.positions[targetIndex] + targetOffset;
                    var pull = index == 0 ? lengthConstraint * spineData.hipPositionFollow : lengthConstraint;
                    spineData.positions[index] = Vector3.Lerp(spineData.positions[index], targetPosition, pull);
                }
                for (int index = 1; index < spineData.positions.Length; index++)
                {
                    var targetIndex = index - 1;
                    var targetOffset = spineData.positions[index] - spineData.positions[targetIndex];
                    var boneLength = Vector3.Magnitude(spineData.restPositions[targetIndex] - spineData.restPositions[index]);
                    targetOffset = targetOffset.normalized * boneLength;
                    var targetPosition = spineData.positions[targetIndex] + targetOffset;
                    spineData.positions[index] = Vector3.Lerp(spineData.positions[index], targetPosition, lengthConstraint);
                }
                // Project head onto target hip to head line to reduce lateral motion artifacts
                //var hipToHead = spineData.positions[^1] - spineData.positions[0];
                //var targetHipToHead = spineData.headTargetPosition - spineData.hipTargetPosition;
                //var projectedHipToHead = Vector3.Project(hipToHead, targetHipToHead);
                //spineData.positions[^1] = spineData.positions[0] + projectedHipToHead;
            }
        }

        static void RebuildRotations(ref SpineData spineData, Quaternion hipRotationOffset, Quaternion headRotationOffset)
        {
            // for (int index = 0; index < spineData.positions.Length - 1; index++) {
            //  Debug.DrawLine(spineData.positions[index], spineData.positions[index + 1], Color.green);
            // }

            for (var index = 0; index < spineData.positions.Length - 1; index++)
            {
                var preRotation = spineData.evenCurve ? spineData.rotations[index] : Quaternion.Slerp(hipRotationOffset, headRotationOffset, spineData.t[index]);
                var restParentOffset = spineData.restPositions[index + 1] - spineData.restPositions[index];
                restParentOffset = preRotation * restParentOffset;
                var parentOffset = spineData.positions[index + 1] - spineData.positions[index];
                var fromTo = SafeFromToRotation(restParentOffset, parentOffset);
                spineData.rotations[index] = fromTo * preRotation * spineData.restRotations[index];
            }
            // The rebuilt hip rotation tilts the hips toward wherever the spine bone landed - keep the target rotation instead.
            if (spineData.hipRotationFollow < 1f)
            {
                spineData.rotations[0] = Quaternion.Slerp(spineData.hipTargetRotation, spineData.rotations[0], spineData.hipRotationFollow);
            }
        }

        static void BuildEvenCurve(ref SpineData spineData, Quaternion hipRotationOffset, Quaternion headRotationOffset)
        {
            int last = spineData.restPositions.Length - 1;
            int segments = last - 1;
            float reach = 0f, weightedReach = 0f;
            for (int index = 0; index < last; index++)
            {
                spineData.rotations[index] = hipRotationOffset;
                float length = index > 0 ? Vector3.Magnitude(spineData.restPositions[index + 1] - spineData.restPositions[index]) : 0f;
                reach += length;
                weightedReach += length * index;
            }

            if (weightedReach > BasisEerieMovement.epsilon)
            {
                Vector3 toHead = spineData.headTargetPosition - spineData.hipTargetPosition - CurveSegment(ref spineData, 0);
                float share = Mathf.Clamp01((toHead.magnitude / reach - 0.1f) * 5f) * reach / weightedReach;
                BendCurveToHead(ref spineData, toHead, share);

                Quaternion remaining = headRotationOffset * Quaternion.Inverse(spineData.rotations[last - 1]);
                if (segments >= 2 && spineData.neckLook > 0f)
                {
                    Vector3 neckDir = CurveSegment(ref spineData, last - 1).normalized;
                    Quaternion swing = remaining * Quaternion.Inverse(Quaternion.AngleAxis(BasisIKMath.TwistAngleRad(remaining, neckDir) * Mathf.Rad2Deg, neckDir));
                    spineData.rotations[last - 1] = Quaternion.Slerp(Quaternion.identity, swing, spineData.neckLook) * spineData.rotations[last - 1];
                    BendCurveToHead(ref spineData, toHead, share);
                    remaining = headRotationOffset * Quaternion.Inverse(spineData.rotations[last - 1]);
                }

                float twist = BasisIKMath.TwistAngleRad(remaining, CurveSegment(ref spineData, last - 1).normalized) * Mathf.Rad2Deg;
                twist /= (segments + 1f) * (segments + 2f);
                for (int index = 1; index < last; index++)
                {
                    spineData.rotations[index] = Quaternion.AngleAxis(twist * index * (index + 1), CurveSegment(ref spineData, index).normalized) * spineData.rotations[index];
                }
            }

            spineData.targetSpinePositions[0] = spineData.hipTargetPosition;
            for (int index = 0; index < last; index++)
            {
                spineData.targetSpinePositions[index + 1] = spineData.targetSpinePositions[index] + CurveSegment(ref spineData, index);
            }
        }

        static void BendCurveToHead(ref SpineData spineData, Vector3 toHead, float share)
        {
            int last = spineData.restPositions.Length - 1;
            for (int iteration = 0; iteration < curveIterations; iteration++)
            {
                Vector3 toTip = Vector3.zero;
                for (int index = 1; index < last; index++)
                {
                    toTip += CurveSegment(ref spineData, index);
                }
                Vector3 axis = Vector3.Cross(toTip, toHead);
                float angle = Mathf.Atan2(axis.magnitude, Vector3.Dot(toTip, toHead)) * Mathf.Rad2Deg;
                if (angle <= curveTolerance)
                {
                    break;
                }
                axis = axis.normalized;
                float step = Mathf.Min(angle * share, curveMaxStep / (last - 1));
                for (int index = 1; index < last; index++)
                {
                    spineData.rotations[index] = Quaternion.AngleAxis(step * index, axis) * spineData.rotations[index];
                }
            }
        }

        static Vector3 CurveSegment(ref SpineData spineData, int index)
        {
            return spineData.rotations[index] * (spineData.restPositions[index + 1] - spineData.restPositions[index]);
        }

        // Keep chest target withing a reasonable reachable range, hopefully preventing weird twisting with low-quality tracking
        static void ClampChestTargetToReach(ref SpineData spineData)
        {
            const int chest = 2;
            int count = spineData.restPositions.Length;
            if (count <= chest + 1)
            {
                return;
            }
            float hipsToChest = 0f, chestToHead = 0f;
            for (int index = 0; index < count - 1; index++)
            {
                float length = Vector3.Magnitude(spineData.restPositions[index + 1] - spineData.restPositions[index]);
                if (index < chest)
                {
                    hipsToChest += length;
                }
                else
                {
                    chestToHead += length;
                }
            }
            Vector3 target = spineData.chestTargetPosition;
            Vector3 fromHips = target - spineData.hipTargetPosition;
            if (fromHips.sqrMagnitude > hipsToChest * hipsToChest)
            {
                target = spineData.hipTargetPosition + fromHips.normalized * hipsToChest;
            }
            Vector3 fromHead = target - spineData.headTargetPosition;
            if (fromHead.sqrMagnitude > chestToHead * chestToHead)
            {
                target = spineData.headTargetPosition + fromHead.normalized * chestToHead;
            }
            spineData.chestTargetPosition = target;
        }
        static void LimitChestTargetToCurve(ref SpineData spineData, Quaternion hipRotationOffset)
        {
            const int chest = 2;
            if (spineData.targetSpinePositions.Length <= chest + 1)
            {
                return;
            }
            Vector3 curveChest = spineData.targetSpinePositions[chest];
            Vector3 chestUp = spineData.targetSpinePositions[chest + 1] - curveChest;
            if (chestUp.sqrMagnitude < BasisEerieMovement.sqrEpsilon)
            {
                return;
            }
            chestUp = chestUp.normalized;
            Vector3 offset = spineData.chestTargetPosition - curveChest;
            Vector3 along = chestUp * Vector3.Dot(offset, chestUp);
            offset = along + (offset - along) * chestHorizontalWeight;

            float maxOffset = spineData.length * chestMaxOffset;
            if (offset.sqrMagnitude > maxOffset * maxOffset)
            {
                offset = offset.normalized * maxOffset;
            }

            Quaternion chestRotationOffset = spineData.chestTargetRotation * Quaternion.Inverse(spineData.restRotations[chest]);
            float hipToChestAngle = Quaternion.Angle(hipRotationOffset, chestRotationOffset);
            offset *= 1f - Mathf.InverseLerp(chestBendFadeStart, chestBendFadeEnd, hipToChestAngle);

            spineData.chestTargetPosition = curveChest + offset;
        }
        static Quaternion SafeFromToRotation(Vector3 from, Vector3 to)
        {
            return from.sqrMagnitude > BasisEerieMovement.sqrEpsilon && to.sqrMagnitude > BasisEerieMovement.sqrEpsilon ? BasisQuaternionExt.FromToRotation(from, to) : Quaternion.identity;
        }
    }
}
