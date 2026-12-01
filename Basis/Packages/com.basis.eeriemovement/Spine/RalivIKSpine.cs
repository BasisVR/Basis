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
        public FixedList512Bytes<Quaternion> curveRotations;
        public FixedList512Bytes<Vector3> targetSpinePositions;
        public FixedList512Bytes<Vector3> hipTargetAlignedSpinePositions;
        public FixedList512Bytes<Vector3> headTargetAlignedSpinePositions;
    }
    public const int iterations = 10;
    public const int curveIterations = 6;
    public const float curveNeckLook = 0.35f;
    public const float curveMaxStep = 90f;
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

        if (spineData.evenCurve)
        {
            BuildEvenCurve(ref spineData, hipRotationOffset, headRotationOffset);
        }
        bool curveOnly = spineData.evenCurve && spineData.chestHintWeight <= 0f;
        if (curveOnly)
        {
            spineData.positions = spineData.targetSpinePositions;
        }

        // SOFT FABRIK
        for (int iteration = 0; iteration < iterations && !curveOnly; iteration++)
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

        // for (int index = 0; index < spineData.positions.Length - 1; index++) {
        //  Debug.DrawLine(spineData.positions[index], spineData.positions[index + 1], Color.green);
        // }

        for (var index = 0; index < spineData.positions.Length - 1; index++)
        {
            var preRotation = spineData.evenCurve ? spineData.curveRotations[index] : Quaternion.Slerp(hipRotationOffset, headRotationOffset, spineData.t[index]);
            var restParentOffset = spineData.restPositions[index + 1] - spineData.restPositions[index];
            restParentOffset = preRotation * restParentOffset;
            var parentOffset = spineData.positions[index + 1] - spineData.positions[index];
            var fromTo = SafeFromToRotation(restParentOffset, parentOffset);
            spineData.rotations[index] = fromTo * preRotation * spineData.restRotations[index];
        }
        spineData.rotations[^1] = spineData.headTargetRotation;
        // The rebuilt hip rotation tilts the hips toward wherever the spine bone landed - keep the target rotation instead.
        if (spineData.hipRotationFollow < 1f)
        {
            spineData.rotations[0] = Quaternion.Slerp(spineData.hipTargetRotation, spineData.rotations[0], spineData.hipRotationFollow);
        }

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

        static void BuildEvenCurve(ref SpineData spineData, Quaternion hipRotationOffset, Quaternion headRotationOffset)
        {
            int last = spineData.restPositions.Length - 1;
            int segments = last - 1;
            spineData.curveRotations.Length = last;
            for (int index = 0; index < last; index++)
            {
                spineData.curveRotations[index] = hipRotationOffset;
            }
            BendCurveToHead(ref spineData);
            if (segments >= 2 && spineData.neckLook > 0f)
            {
                Quaternion remaining = headRotationOffset * Quaternion.Inverse(spineData.curveRotations[last - 1]);
                Vector3 neckDir = CurveSegment(ref spineData, last - 1).normalized;
                Quaternion swing = remaining * Quaternion.Inverse(Quaternion.AngleAxis(BasisIKMath.TwistAngleRad(remaining, neckDir) * Mathf.Rad2Deg, neckDir));
                spineData.curveRotations[last - 1] = Quaternion.Slerp(Quaternion.identity, swing, spineData.neckLook) * spineData.curveRotations[last - 1];
                BendCurveToHead(ref spineData);
            }
            if (segments >= 1)
            {
                Quaternion remaining = headRotationOffset * Quaternion.Inverse(spineData.curveRotations[last - 1]);
                float twist = BasisIKMath.TwistAngleRad(remaining, CurveSegment(ref spineData, last - 1).normalized) * Mathf.Rad2Deg;
                for (int index = 1; index < last; index++)
                {
                    float share = index * (index + 1f) / ((segments + 1f) * (segments + 2f));
                    spineData.curveRotations[index] = Quaternion.AngleAxis(twist * share, CurveSegment(ref spineData, index).normalized) * spineData.curveRotations[index];
                }
            }
            Vector3 position = spineData.hipTargetPosition;
            for (int index = 0; index <= last; index++)
            {
                spineData.targetSpinePositions[index] = position;
                if (index < last)
                {
                    position += CurveSegment(ref spineData, index);
                }
            }
        }

        static void BendCurveToHead(ref SpineData spineData)
        {
            int last = spineData.restPositions.Length - 1;
            int segments = last - 1;
            float reach = 0f, weightedReach = 0f;
            for (int index = 1; index < last; index++)
            {
                float length = Vector3.Magnitude(spineData.restPositions[index + 1] - spineData.restPositions[index]);
                reach += length;
                weightedReach += length * index / segments;
            }
            if (weightedReach <= BasisEerieMovement.epsilon)
            {
                return;
            }
            Vector3 toHead = spineData.headTargetPosition - spineData.hipTargetPosition - CurveSegment(ref spineData, 0);
            float confidence = Mathf.Clamp01((toHead.magnitude / reach - 0.1f) * 5f);
            if (confidence <= 0f)
            {
                return;
            }
            float gain = reach / weightedReach;
            for (int iteration = 0; iteration < curveIterations; iteration++)
            {
                Vector3 toTip = Vector3.zero;
                for (int index = 1; index < last; index++)
                {
                    toTip += CurveSegment(ref spineData, index);
                }
                Vector3 cross = Vector3.Cross(toTip, toHead);
                float crossLength = cross.magnitude;
                if (crossLength <= BasisEerieMovement.sqrEpsilon)
                {
                    break;
                }
                Vector3 axis = cross / crossLength;
                float step = Mathf.Min(Mathf.Atan2(crossLength, Vector3.Dot(toTip, toHead)) * Mathf.Rad2Deg * gain, curveMaxStep) * confidence;
                for (int index = 1; index < last; index++)
                {
                    spineData.curveRotations[index] = Quaternion.AngleAxis(step * index / segments, axis) * spineData.curveRotations[index];
                }
            }
        }

        static Vector3 CurveSegment(ref SpineData spineData, int index)
        {
            return spineData.curveRotations[index] * (spineData.restPositions[index + 1] - spineData.restPositions[index]);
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
        static Quaternion SafeFromToRotation(Vector3 from, Vector3 to)
        {
            return from.sqrMagnitude > BasisEerieMovement.sqrEpsilon && to.sqrMagnitude > BasisEerieMovement.sqrEpsilon ? BasisQuaternionExt.FromToRotation(from, to) : Quaternion.identity;
        }
    }
}
