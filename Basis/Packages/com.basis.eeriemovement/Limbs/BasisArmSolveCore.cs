using Unity.Burst;
using UnityEngine;
namespace Basis.IK
{
    [BurstCompile]
    public static class BasisArmSolveCore
    {
        public const float MinElbowInteriorDeg = 20f;
        public const float HeadFadeStartSin = 0.15f, HeadFadeFullSin = 0.45f, RestOutward = 0.35f, RestBack = 0.25f;
        public const float MinReachFraction = 0.05f, MinReachDirectionFraction = 0.15f,ModelWeight = 0.85f, TeleportFraction = 0.6f;
        public const float ForearmHandTwistShare = 0.70f, UpperArmHandTwistShare = 0.25f;
        public const float HandRollBiasDeg = 40f, HandTwistLimitDeg = 180f;
        public const float UpperArmPoleTwistShare = 0.5f, UpperArmPoleUnwrapMaxDeg = 270f;
        public const float UpperArmPoleRaisedShare = 1f, UpperArmPoleRaiseStart = 0.1f, UpperArmPoleRaiseEnd = 0.8f;
        public const float UpperArmPoleSoftLimitDeg = 60f, UpperArmPoleOverLimitSlope = 0.35f;
        public const float ShoulderUpperRollShare = 0.2f, ShoulderUpperRollMaxDeg = 20f;
        public const float OverheadPushStart = 0.15f, OverheadPushEnd = 0.6f, OverheadPushOutShift = 0.35f, ForwardPushOuterStart = 2.0f;
        public const float HandTiltHintPush = 0.5f, BehindHintStart = 0.05f, BehindHintEnd = 0.6f, BehindHintInward = 0.8f;
        public const float TrackerHintBias = 0.06f;
        public const float OverShoulderUp = 0.8f, OverShoulderForward = 0.4f, OverShoulderBehindStart = 0f, OverShoulderBehindEnd = 0.3f, OverShoulderLowStart = -0.2f, OverShoulderLowEnd = 0.1f, OverShoulderOutwardSwingDeg = 60f;
        public const float TrackerRotationOnlyStartDeg = 150f, TrackerRotationOnlyEndDeg = 165f, TrackerRotationOnlySmoothTime = 0.1f;
        public const float MaxReachBendFraction = 0.0007f;
        const float epsilon = 1e-5f, sqrEpsilon = 1e-8f;
        public static void Frame(Vector3 axis, Vector3 torsoUp, Vector3 torsoForward, Vector3 torsoOut, out Vector3 ex, out Vector3 ey)
        {
            Vector3 et = Vector3.Normalize(-torsoOut * 0.45f - torsoUp * 0.6f - torsoForward * 0.65f);
            Vector3 er = -torsoUp - et * Vector3.Dot(-torsoUp, et);
            float erSqr = er.sqrMagnitude;
            er = erSqr > sqrEpsilon ? er / Mathf.Sqrt(erSqr) : Vector3.Cross(et, torsoForward).normalized;
            Vector3 krt = Vector3.Cross(axis - et, er), kx = Vector3.Cross(krt, axis);
            float kxSqr = kx.sqrMagnitude;
            if (kxSqr > sqrEpsilon)
            {
                ex = kx / Mathf.Sqrt(kxSqr);
            }
            else
            {
                ex = er - axis * Vector3.Dot(er, axis);
                if (ex.sqrMagnitude < sqrEpsilon) ex = torsoForward - axis * Vector3.Dot(torsoForward, axis);
                ex = ex.normalized;
            }
            ey = Vector3.Cross(axis, ex);
        }
        public static float DirToDeg(Vector3 dir, Vector3 ex, Vector3 ey) => Mathf.Atan2(Vector3.Dot(dir, ey), Vector3.Dot(dir, ex)) * Mathf.Rad2Deg;
        public static Vector3 DegToDir(float deg, Vector3 ex, Vector3 ey)
        {
            float r = deg * Mathf.Deg2Rad;
            return ex * Mathf.Cos(r) + ey * Mathf.Sin(r);
        }
        public static float Wrap(float deg) => deg - 360f * Mathf.Floor((deg + 180f) / 360f);
        public static float MinReach(float upper, float lower)
        {
            float c = Mathf.Cos(MinElbowInteriorDeg * Mathf.Deg2Rad), d2 = upper * upper + lower * lower - 2f * upper * lower * c;
            return Mathf.Max(Mathf.Max(d2 > 0f ? Mathf.Sqrt(d2) : 0f, Mathf.Abs(upper - lower) + epsilon), MinReachFraction * (upper + lower));
        }
        public static Vector3 Hinge(Vector3 elbowDir, Vector3 axis, float side) => Vector3.Cross(elbowDir, axis) * side;
        internal static float Smoothstep(float a, float b, float v)
        {
            float t = b > a ? Mathf.Clamp01((v - a) / (b - a)) : (v >= b ? 1f : 0f);
            return t * t * (3f - 2f * t);
        }
        static Vector3 Swing(Vector3 from, Vector3 to, Vector3 v) => to.sqrMagnitude < sqrEpsilon ? v : BasisQuaternionExt.FromToRotation(from, to) * v;
        public static void Solve(in BasisArmSolveInput i, ref BasisArmState state, out BasisArmSolveResult r)
        {
            r = default;
            float upper = (i.RestElbow - i.Shoulder).magnitude, lower = (i.RestHand - i.RestElbow).magnitude;
            if (upper <= epsilon || lower <= epsilon)
            {
                return;
            }

            Vector3 toTarget = i.TargetPosition - i.Shoulder;
            float reachDistance = toTarget.magnitude, minReach = MinReach(upper, lower);
            Vector3 axis;
            // Inside min reach the hand still follows the target's direction, just held out on the min reach sphere.
            // Only when the target is nearly on the shoulder (direction is unreliable) fall back to the last axis.
            if (reachDistance > minReach * MinReachDirectionFraction)
            {
                axis = toTarget / reachDistance;
            }
            else
            {
                bool useLast = state.Seeded && state.LastAxis.sqrMagnitude > sqrEpsilon;
                axis = useLast ? state.LastAxis : reachDistance > epsilon ? toTarget / reachDistance : (i.RestHand - i.Shoulder).normalized;
            }

            // The tracked hand is a hard endpoint. Only move it off the controller
            // when the target is outside the arm's anatomical reach interval.
            float dEff = Mathf.Max(SoftMaxReach(reachDistance, upper + lower, i.ReachSoftness), minReach);
            r.ReachRatio = reachDistance / (upper + lower);
            float cosAlpha = Mathf.Clamp((upper * upper + dEff * dEff - lower * lower) / (2f * upper * dEff), -1f, 1f), sinAlpha = Mathf.Sqrt(Mathf.Max(0f, 1f - cosAlpha * cosAlpha));
            Vector3 center = i.Shoulder + axis * (upper * cosAlpha);
            float radius = upper * sinAlpha;
            r.ElbowDeg = Mathf.Acos(Mathf.Clamp((upper * upper + lower * lower - dEff * dEff) / (2f * upper * lower), -1f, 1f)) * Mathf.Rad2Deg;
            Frame(axis, i.TorsoUp, i.TorsoForward, i.TorsoOut, out Vector3 ex, out Vector3 ey);

            float chain = upper + lower;
            Vector3 handPos = i.Shoulder + axis * dEff;
            Quaternion restHandInv = Quaternion.Inverse(i.RestHandRotation);
            Vector3 palmLocal = restHandInv * Swing(i.TorsoOut, (i.RestElbow - i.Shoulder).normalized, -i.TorsoUp), fwdLocal = restHandInv * (i.RestHand - i.RestElbow).normalized;
            Vector3 palm = i.TargetRotation * palmLocal, handFwd = i.TargetRotation * fwdLocal;

            // If we don't have an elbow hint (active elbow tracker) then we make our own and position it accordingly.
            Vector3 worldHint = i.HintPosition;
            if (!i.HasTrackerHint)
            {
                // Start behind and below the hand.
                worldHint = handPos - i.TorsoForward * (chain * 0.6f) - i.TorsoUp * (chain * 0.3f);

                // Keep the elbow hint behind the vertical shoulder/hand plane since realistically it should never swing out forwards.
                // The plane normal is kept horizontal so the hint's up/down placement is never mirrored.
                Vector3 planeFront = Vector3.Cross(axis, i.TorsoUp);
                float planeFrontLen = planeFront.magnitude;
                if (planeFrontLen > epsilon)
                {
                    planeFront /= planeFrontLen;
                    float facing = Vector3.Dot(planeFront, i.TorsoForward);
                    if (facing < 0f) { planeFront = -planeFront; facing = -facing; }
                    float behindFade = Smoothstep(0.1f, 0.3f, facing * planeFrontLen); // Fades out when the arm points forward or straight up
                    float front = Vector3.Dot(worldHint - i.Shoulder, planeFront);
                    if (front > 0f) worldHint -= planeFront * (2f * front * behindFade);
                }

                // Stick the elbow outward a bit, and more so if the hand is moved inward toward the torso so it doesn't clip inside.
                // Applied after the behind plane check so the outward push never gets mirrored inward.
                float chestToHandForward = Vector3.Dot(handPos - i.Chest, i.TorsoForward) / chain; // How far the hand is in front of the chest (negative when behind)
                float shoulderToHand = Vector3.Dot(handPos - i.Shoulder, i.TorsoOut) / chain;  // How far the hand is away from the shoulder sideways
                float chestToShoulder = Vector3.Dot(i.Shoulder - i.Chest, i.TorsoOut) / chain; // How far the shoulder is from the chest sideways
                float inward = Smoothstep(-chestToShoulder / 2.0f, chestToShoulder * 2f, -shoulderToHand); // How far the hand has moved inward past the shoulder
                float outPush = (0.3f + inward * 0.6f) * chain; // How far to push the elbow hint to the side
                float overheadShift = Smoothstep(OverheadPushStart, OverheadPushEnd, Vector3.Dot(handPos - i.Shoulder, i.TorsoUp) / chain) * OverheadPushOutShift;
                float forwardInward = Smoothstep(-chestToShoulder * ForwardPushOuterStart - overheadShift, chestToShoulder * 2f - overheadShift, -shoulderToHand);
                float forwardPush = Smoothstep(-chestToShoulder * 4.0f, 0, chestToHandForward) * forwardInward * chain; // How far to push the elbow hint forward
                worldHint += i.TorsoOut * outPush + i.TorsoForward * forwardPush;

                // Reaching behind: gradually pull the elbow hint in toward the torso so the elbow tucks instead of flaring out.
                float shoulderToHandForward = Vector3.Dot(handPos - i.Shoulder, i.TorsoForward) / chain; // Negative when the hand is behind the shoulder
                float behind = Smoothstep(BehindHintStart, BehindHintEnd, -shoulderToHandForward);
                worldHint -= i.TorsoOut * (behind * BehindHintInward * chain);

                // Nudge the elbow hint up/down with hand roll. A flat palm is neutral, thumb tilted down raises the elbow, thumb tilted up lowers it.
                state.HandRollDeg = HandRollDeg(i, palm, handFwd, out float rollWeight);
                worldHint -= i.TorsoUp * (HandRollPush(state.HandRollDeg) * rollWeight * HandTiltHintPush * chain);
            }

            // Project the hint onto the elbow circle to get the swivel angle.
            Vector3 hintDir = worldHint - center;
            hintDir -= axis * Vector3.Dot(hintDir, axis);
            float side = i.IsLeft ? 1f : -1f;

            // Near full extension a tracked elbow sits on the shoulder/hand line, so the direction of its offset is mostly noise and the arm twists around.
            // Push the hint a fixed distance along the bend direction: the offset then never shrinks below the push, so small noise can't flip it,
            // and once the arm bends the real offset outgrows the push and takes over on its own.
            // Close to straight (90%+), the position is dropped entirely so a tracker that drifts off the line can't twist the arm; only its rotation steers.
            bool rotationOnly = i.HasTrackerHint && i.HintRotationOnly && i.HasHintRotation;
            if (i.HasTrackerHint)
            {
                float positionWeight = rotationOnly ? 0f : 1f - Smoothstep(TrackerRotationOnlyStartDeg, TrackerRotationOnlyEndDeg, r.ElbowDeg);
                hintDir = hintDir * positionWeight + TrackerHintBiasDir(i, state, axis, side, ex, ey) * (TrackerHintBias * chain);
            }
            float targetDeg = hintDir.sqrMagnitude > sqrEpsilon ? DirToDeg(hintDir.normalized, ex, ey) : BodyPrior(i, axis, ex, ey);
            if (!i.HasTrackerHint)
            {
                targetDeg = OverShoulderLift(i, handPos, axis, ex, ey, chain, targetDeg);
            }

            // Smooth the swivel toward the target or teleport if needed
            float swivelDeg;
            bool teleport = state.Seeded && (i.TargetPosition - state.LastTarget).sqrMagnitude > TeleportFraction * TeleportFraction * chain * chain;
            if (!state.Seeded || teleport || i.Dt <= 0f)
            {
                state.TwistSeeded = false;
                swivelDeg = targetDeg;
            }
            else
            {
                // A tracked elbow has its own smoothing, so only smooth it near full extension, where the swivel comes from the tracker's rotation alone.
                // Otherwise, use the internal smoothing.
                float smoothing = !i.HasTrackerHint ? i.SmoothTime : TrackerRotationOnlySmoothTime * Smoothstep(TrackerRotationOnlyStartDeg, TrackerRotationOnlyEndDeg, r.ElbowDeg);
                float delta = Wrap(targetDeg - state.SwivelDeg), alpha = smoothing > 1e-4f ? 1f - Mathf.Exp(-i.Dt / smoothing) : 1f, step = delta * alpha;
                float maxStep = i.MaxRateDeg > 0f ? i.MaxRateDeg * i.Dt : float.MaxValue;
                if (step > maxStep) step = maxStep; else if (step < -maxStep) step = -maxStep;
                swivelDeg = Wrap(state.SwivelDeg + step);
            }

            Vector3 finalDir = DegToDir(swivelDeg, ex, ey), finalElbow = center + finalDir * radius;
            Joints(i, finalElbow, finalDir, axis, side, palm, handFwd, out r.HumeralDeg, out r.PronationDeg, out r.WristFlexDeg, out r.WristDevDeg);

            r.Elbow = finalElbow;
            r.Hand = handPos;
            r.Hinge = Hinge(finalDir, axis, side);
            r.Valid = true;
            state.SwivelDeg = swivelDeg;
            state.Seeded = true;
            state.LastTarget = i.TargetPosition;
            state.LastAxis = axis;
            state.HintPosition = i.HintPosition;
            state.ConstrainedHintPosition = worldHint;
            state.PriorDir = DegToDir(targetDeg, ex, ey);
            state.ElbowDir = finalDir;
            state.ReachRatio = r.ReachRatio;
            state.ElbowDeg = r.ElbowDeg;
            state.HumeralDeg = r.HumeralDeg;
            state.PronationDeg = r.PronationDeg;
            state.WristFlexDeg = r.WristFlexDeg;
            state.WristDevDeg = r.WristDevDeg;
        }
        static float OverShoulderLift(in BasisArmSolveInput i, Vector3 handPos, Vector3 axis, Vector3 ex, Vector3 ey, float chain, float targetDeg)
        {
            Vector3 toHand = (handPos - i.Shoulder) / chain;
            float weight = Smoothstep(OverShoulderBehindStart, OverShoulderBehindEnd, -Vector3.Dot(toHand, i.TorsoForward)) * Smoothstep(OverShoulderLowStart, OverShoulderLowEnd, Vector3.Dot(toHand, i.TorsoUp));
            if (weight <= 0f)
            {
                return targetDeg;
            }
            Vector3 lift = i.TorsoUp * OverShoulderUp + i.TorsoForward * OverShoulderForward;
            lift -= axis * Vector3.Dot(lift, axis);
            if (lift.sqrMagnitude < sqrEpsilon)
            {
                return targetDeg;
            }
            float delta = Wrap(DirToDeg(lift.normalized, ex, ey) - targetDeg);
            Vector3 outward = i.TorsoOut - axis * Vector3.Dot(i.TorsoOut, axis);
            if (Mathf.Abs(delta) > OverShoulderOutwardSwingDeg && Vector3.Dot(DegToDir(targetDeg + delta * 0.5f, ex, ey), outward) < 0f)
            {
                delta -= Mathf.Sign(delta) * 360f;
            }
            return Wrap(targetDeg + delta * weight);
        }
        static void Joints(in BasisArmSolveInput i, Vector3 elbow, Vector3 dir, Vector3 axis, float side, Vector3 palm, Vector3 handFwd, out float humeralDeg, out float pronationDeg, out float flexDeg, out float devDeg)
        {
            Vector3 u = (elbow - i.Shoulder).normalized, w = i.TargetPosition - elbow;
            float wSqr = w.sqrMagnitude;
            w = wSqr > sqrEpsilon ? w / Mathf.Sqrt(wSqr) : axis;
            Vector3 h = Hinge(dir, axis, side), hSwing = Swing(-i.TorsoUp, u, i.TorsoOut);
            hSwing -= u * Vector3.Dot(hSwing, u);
            humeralDeg = hSwing.sqrMagnitude > sqrEpsilon ? Vector3.SignedAngle(hSwing.normalized, h, u) * side : 0f;
            Vector3 p = palm - w * Vector3.Dot(palm, w);
            Vector3 pN = p.sqrMagnitude > sqrEpsilon ? p.normalized : -h, thumb = Vector3.Cross(w, pN) * side;
            pronationDeg = Vector3.SignedAngle(-h, pN, w) * -side;
            float along = Vector3.Dot(handFwd, w);
            flexDeg = Mathf.Atan2(Vector3.Dot(handFwd, pN), along) * Mathf.Rad2Deg;
            devDeg = Mathf.Atan2(Vector3.Dot(handFwd, thumb), along) * Mathf.Rad2Deg;
        }
        // The elbow hinge axis in the rest pose; Pose maps this onto the solved hinge.
        static Vector3 RestHinge(in BasisArmSolveInput i, Vector3 u0)
        {
            Vector3 h0 = Swing(i.TorsoOut, u0, i.TorsoUp);
            h0 -= u0 * Vector3.Dot(h0, u0);
            if (h0.sqrMagnitude < sqrEpsilon) h0 = i.TorsoUp;
            return h0.normalized;
        }
        // Elbow direction (perpendicular to the shoulder/hand axis) implied by the elbow tracker's rotation.
        // HintRotation is the tracker mapped onto the lower arm bone, so running Pose's rest hinge through it gives the live hinge, and Hinge() inverted gives the bend.
        static bool TrackerBendDir(in BasisArmSolveInput i, Vector3 axis, float side, out Vector3 dir)
        {
            Vector3 hinge = i.HintRotation * (Quaternion.Inverse(i.RestMidRotation) * RestHinge(i, (i.RestElbow - i.Shoulder).normalized));
            dir = Vector3.Cross(axis, hinge) * side;
            dir -= axis * Vector3.Dot(dir, axis);
            float dirSqr = dir.sqrMagnitude;
            if (dirSqr < sqrEpsilon)
            {
                return false;
            }
            dir /= Mathf.Sqrt(dirSqr);
            return true;
        }
        // Direction to push a tracked elbow hint: the bend implied by the tracker's rotation, else last frame's elbow, else the body prior.
        static Vector3 TrackerHintBiasDir(in BasisArmSolveInput i, in BasisArmState state, Vector3 axis, float side, Vector3 ex, Vector3 ey)
        {
            if (i.HasHintRotation && TrackerBendDir(i, axis, side, out Vector3 rotDir))
            {
                return rotDir;
            }
            if (state.Seeded)
            {
                Vector3 last = state.ElbowDir - axis * Vector3.Dot(state.ElbowDir, axis);
                float lastSqr = last.sqrMagnitude;
                if (lastSqr > sqrEpsilon)
                {
                    return last / Mathf.Sqrt(lastSqr);
                }
            }
            return DegToDir(BodyPrior(i, axis, ex, ey), ex, ey);
        }
        static float SoftMaxReach(float d, float full, float softness)
        {
            float cap = full * (1f - MaxReachBendFraction);
            float span = Mathf.Max(full * 2f * MaxReachBendFraction, full * BasisIKMath.MaxReachSoftFraction * BasisIKMath.Saturate(softness));
            return BasisIKMath.SoftCap(d, cap, span);
        }
        static float RestPrior(in BasisArmSolveInput i, Vector3 axis, Vector3 ex, Vector3 ey)
        {
            Vector3 rest = i.TorsoOut * RestOutward - i.TorsoForward * RestBack - i.TorsoUp;
            rest -= axis * Vector3.Dot(rest, axis);
            if (rest.sqrMagnitude < sqrEpsilon)
            {
                rest = i.TorsoOut - axis * Vector3.Dot(i.TorsoOut, axis);
            }
            return DirToDeg(rest.normalized, ex, ey);
        }
        static float BodyPrior(in BasisArmSolveInput i, Vector3 axis, Vector3 ex, Vector3 ey)
        {
            float restDeg = RestPrior(i, axis, ex, ey);
            Vector3 blend = DegToDir(restDeg, ex, ey);
            if (i.HasHead)
            {
                Vector3 f = i.TargetPosition - i.HeadPosition;
                float fLen = f.magnitude;
                if (fLen > epsilon)
                {
                    Vector3 fp = f - axis * Vector3.Dot(f, axis);
                    float sin = fp.magnitude / fLen, w = Smoothstep(HeadFadeStartSin, HeadFadeFullSin, sin);
                    if (w > 0f)
                    {
                        Vector3 mix = fp / (sin * fLen) * w + blend * (1f - w);
                        if (mix.sqrMagnitude > sqrEpsilon) blend = mix.normalized;
                    }
                }
            }
            float chain = (i.RestElbow - i.Shoulder).magnitude + (i.RestHand - i.RestElbow).magnitude;
            Vector3 toHand = (i.TargetPosition - i.Shoulder) / Mathf.Max(chain, epsilon);
            Vector3 m = BasisArmPriorModel.ElbowDir(new Vector3(Vector3.Dot(toHand, i.TorsoOut), Vector3.Dot(toHand, i.TorsoUp), Vector3.Dot(toHand, i.TorsoForward)));
            Vector3 model = i.TorsoOut * m.x + i.TorsoUp * m.y + i.TorsoForward * m.z;
            model -= axis * Vector3.Dot(model, axis);
            if (model.sqrMagnitude > sqrEpsilon)
            {
                Vector3 mix = model.normalized * ModelWeight + blend * (1f - ModelWeight);
                if (mix.sqrMagnitude > sqrEpsilon) blend = mix.normalized;
            }
            return DirToDeg(blend, ex, ey);
        }
        public static void Pose(in BasisArmSolveInput i, in BasisArmSolveResult r, Quaternion restUpperRot, Quaternion restLowerRot, ref BasisArmState state, out Quaternion upperRot, out Quaternion lowerRot, out float forearmRollDeg)
        {
            Vector3 u0 = (i.RestElbow - i.Shoulder).normalized, w0 = (i.RestHand - i.RestElbow).normalized, u = (r.Elbow - i.Shoulder).normalized, w = (r.Hand - r.Elbow).normalized;
            Vector3 h0 = RestHinge(i, u0);
            Quaternion upperSwing = BasisQuaternionExt.FromToRotation(u0, u);
            upperRot = upperSwing * restUpperRot;
            state.UpperRollDeg = 0f;
            if (HingeRollDeg(upperSwing * h0, u, r.Hinge, out float poleDeg))
            {
                state.UpperRollDeg = CompressPoleRoll(UnwrapPole(poleDeg, ref state) * UpperArmPoleShare(u, i.TorsoUp));
                upperRot = Quaternion.AngleAxis(state.UpperRollDeg, u) * upperRot;
            }
            lowerRot = Align(restLowerRot, w0, w, h0, r.Hinge, 1f);
            float twist = ContinueTwist(i, HandTwistDeg(i, r.Hand - r.Elbow, lowerRot, restLowerRot), ref state);
            forearmRollDeg = twist * ForearmHandTwistShare;
            float upperRollDeg = twist * UpperArmHandTwistShare;
            if (upperRollDeg > 0.001f || upperRollDeg < -0.001f)
            {
                upperRot = Quaternion.AngleAxis(upperRollDeg, u) * upperRot;
            }
        }
        public static float UpperArmPoleShare(Vector3 upperDir, Vector3 torsoUp)
        {
            float raised = Smoothstep(UpperArmPoleRaiseStart, UpperArmPoleRaiseEnd, Vector3.Dot(upperDir, torsoUp));
            return UpperArmPoleTwistShare + (UpperArmPoleRaisedShare - UpperArmPoleTwistShare) * raised;
        }
        public static float CompressPoleRoll(float deg)
        {
            float a = Mathf.Abs(deg);
            return a <= UpperArmPoleSoftLimitDeg ? deg : Mathf.Sign(deg) * (UpperArmPoleSoftLimitDeg + (a - UpperArmPoleSoftLimitDeg) * UpperArmPoleOverLimitSlope);
        }
        public static float ExpandPoleRoll(float deg)
        {
            float a = Mathf.Abs(deg);
            return a <= UpperArmPoleSoftLimitDeg || UpperArmPoleOverLimitSlope <= epsilon ? deg : Mathf.Sign(deg) * (UpperArmPoleSoftLimitDeg + (a - UpperArmPoleSoftLimitDeg) / UpperArmPoleOverLimitSlope);
        }
        public static float UnwrapPole(float poleDeg, ref BasisArmState state)
        {
            if (state.PoleSeeded)
            {
                float near = state.UpperPoleDeg + Wrap(poleDeg - state.UpperPoleDeg);
                if (near <= UpperArmPoleUnwrapMaxDeg && near >= -UpperArmPoleUnwrapMaxDeg) poleDeg = near;
            }
            state.UpperPoleDeg = poleDeg;
            state.PoleSeeded = true;
            return poleDeg;
        }
        public static float HandRollDeg(in BasisArmSolveInput i, Vector3 palm, Vector3 handFwd, out float weight)
        {
            float sideSign = i.IsLeft ? 1f : -1f;
            Vector3 rollUp = i.TorsoUp - handFwd * Vector3.Dot(i.TorsoUp, handFwd);
            weight = rollUp.magnitude;
            if (weight < epsilon)
            {
                weight = 0f;
                return 0f;
            }
            rollUp /= weight;
            Vector3 palmSide = Vector3.Cross(handFwd, palm) * sideSign, rollFlat = Vector3.Cross(rollUp, handFwd) * sideSign;
            float deg = Mathf.Atan2(Vector3.Dot(palmSide, rollUp), Vector3.Dot(palmSide, rollFlat)) * Mathf.Rad2Deg;
            return Wrap(deg - HandRollBiasDeg) + HandRollBiasDeg;
        }
        public static float HandRollPush(float rollDeg)
        {
            float span = rollDeg < 0f ? 180f - HandRollBiasDeg : 180f + HandRollBiasDeg;
            return span > epsilon ? Mathf.Sin(Mathf.PI * rollDeg / span) : 0f;
        }
        public static float HandTwistDeg(in BasisArmSolveInput i, Vector3 forearm, Quaternion lowerRot, Quaternion restLowerRot)
        {
            return Wrap(RawHandTwistDeg(i.TargetRotation, i.RestHandRotation, forearm, lowerRot, restLowerRot));
        }
        public static float ContinueTwist(in BasisArmSolveInput i, float twistDeg, ref BasisArmState state)
        {
            if (state.TwistSeeded)
            {
                twistDeg = state.HandTwistDeg + Wrap(twistDeg - state.HandTwistDeg);
            }
            twistDeg = Mathf.Clamp(twistDeg, -HandTwistLimitDeg, HandTwistLimitDeg);
            state.HandTwistDeg = twistDeg;
            state.TwistSeeded = true;
            return twistDeg;
        }
        public static float RawHandTwistDeg(Quaternion handRot, Quaternion restHandRot, Vector3 forearm, Quaternion lowerRot, Quaternion restLowerRot)
        {
            float forearmSqr = forearm.sqrMagnitude;
            if (forearmSqr < sqrEpsilon)
            {
                return 0f;
            }
            Quaternion lowerInv = Quaternion.Inverse(lowerRot);
            Quaternion delta = lowerInv * handRot * Quaternion.Inverse(Quaternion.Inverse(restLowerRot) * restHandRot);
            return BasisTwistSolveCore.SignedTwistAngleDeg(delta, lowerInv * (forearm / Mathf.Sqrt(forearmSqr)));
        }
        public static bool TwistFromPose(Quaternion handRot, Quaternion restHandRot, Vector3 forearm, Quaternion lowerRot, Quaternion restLowerRot, out float twistDeg)
        {
            float leftover = 1f - ForearmHandTwistShare;
            if (leftover <= epsilon || forearm.sqrMagnitude < sqrEpsilon)
            {
                twistDeg = 0f;
                return false;
            }
            twistDeg = RawHandTwistDeg(handRot, restHandRot, forearm, lowerRot, restLowerRot) / leftover;
            return true;
        }
        // Swing rest so from points along to, then roll about to by twistShare of the angle that lines the rest hinge up with hinge.
        static Quaternion Align(Quaternion rest, Vector3 from, Vector3 to, Vector3 hingeRest, Vector3 hinge, float twistShare)
        {
            Quaternion swing = BasisQuaternionExt.FromToRotation(from, to), rot = swing * rest;
            if (HingeRollDeg(swing * hingeRest, to, hinge, out float deg))
            {
                rot = Quaternion.AngleAxis(deg * twistShare, to) * rot;
            }
            return rot;
        }
        static bool HingeRollDeg(Vector3 hNow, Vector3 to, Vector3 hinge, out float deg)
        {
            hNow -= to * Vector3.Dot(hNow, to);
            Vector3 hWant = hinge - to * Vector3.Dot(hinge, to);
            if (hNow.sqrMagnitude < sqrEpsilon || hWant.sqrMagnitude < sqrEpsilon)
            {
                deg = 0f;
                return false;
            }
            deg = Vector3.SignedAngle(hNow.normalized, hWant.normalized, to);
            return true;
        }
    }
    [BurstCompile]
    public static class BasisShoulderSolveCore
    {
        public const float ElevationStartDeg = 80f, ElevationEndDeg = 180f, ElevationMaxDeg = 45f;
        public const float RetractionStartDeg = 70f, RetractionSlope = -0.22f, RetractionIntercept = 15.4f;
        public const float RetractionShare = 0.5f, ForwardReachStart = 0.35f, ForwardReachFullDeg = 30f, CrossBodyDeg = 20f, BehindStart = 0.05f, BehindEnd = 0.8f, BehindFullDeg = 17.5f, BehindTwistDeg = 20f;
        public const float MaxElbowDeg = 90f;
        public const float HeadReachProtractDeg = 15f, HeadReachUpStart = 0.1f, HeadReachUpEnd = 0.6f, HeadReachInStart = -0.25f, HeadReachInEnd = 0.25f;
        public const float ShrugSqueezeStart = 0.02f, ShrugSqueezeFull = 0.3f, ShrugMaxDeg = 30f;
        public const float UpsideDownFull = 0.9f, UpsideDownEarlyDeg = 40f, UpsideDownNearReach = 0.3f, UpsideDownFarReach = 0.7f;
        const float epsilon = 1e-5f, sqrEpsilon = 1e-8f;
        public static void Solve(in BasisShoulderSolveInput i, out BasisShoulderSolveResult r)
        {
            r = default;
            Vector3 clavicle = i.UpperArmPos - i.ShoulderPos, toHand = i.HandTargetPos - i.UpperArmPos;
            float clavLen = clavicle.magnitude, armLen = Mathf.Max(i.ArmLength, epsilon), reach = toHand.magnitude;
            if (clavLen < epsilon || reach < epsilon)
            {
                return;
            }

            // Shoulder yaw follows the hand along the torso's forward axis: forward reach protracts, backward reach retracts
            float forward = Vector3.Dot(toHand, i.TorsoForward) / armLen, medial = -Vector3.Dot(toHand, i.TorsoOut) / armLen;
            float prot = BasisArmSolveCore.Smoothstep(ForwardReachStart, 1f, forward) * ForwardReachFullDeg + Mathf.Clamp01(medial) * CrossBodyDeg;

            // Rotate shoulder up when arm is raised. A tracked elbow gives the upper arm's real direction, so use it over the hand.
            Vector3 toElbow = i.ElbowPos - i.UpperArmPos;
            bool useElbow = i.HasElbow && toElbow.sqrMagnitude > sqrEpsilon;
            Vector3 dir = useElbow ? toElbow.normalized : toHand / reach;
            float elevation = Vector3.Angle(-i.TorsoUp, dir), liftStart = ElevationStartDeg, shrug = 0f;
            if (useElbow)
            {
                // If the tracker moves closer to the shoulder then we raise the shoulder
                if (i.UpperArmLength > epsilon)
                {
                    float squeeze = (i.UpperArmLength - toElbow.magnitude) / i.UpperArmLength;
                    shrug = ShrugMaxDeg * BasisArmSolveCore.Smoothstep(ShrugSqueezeStart, ShrugSqueezeFull, squeeze);
                }
            }
            else if (i.HandBack.sqrMagnitude > sqrEpsilon)
            {
                // When palm is rotated upward and close to the shoulder, raise it
                float upsideDown = BasisArmSolveCore.Smoothstep(0f, UpsideDownFull, -Vector3.Dot(i.HandBack.normalized, i.TorsoUp));
                float near = 1f - BasisArmSolveCore.Smoothstep(UpsideDownNearReach, UpsideDownFarReach, reach / armLen);
                liftStart -= UpsideDownEarlyDeg * upsideDown * near;
            }

            // Take the larger of the arm-height lift and the shrug so they don't stack.
            float elev = Mathf.Max(ElevationMaxDeg * BasisArmSolveCore.Smoothstep(liftStart, ElevationEndDeg, elevation), shrug);
            float behind = BasisArmSolveCore.Smoothstep(BehindStart, BehindEnd, -forward);
            prot -= behind * BehindFullDeg;

            float raisedUp = Vector3.Dot(toHand, i.TorsoUp) / armLen;
            float headReach = BasisArmSolveCore.Smoothstep(HeadReachUpStart, HeadReachUpEnd, raisedUp) * BasisArmSolveCore.Smoothstep(HeadReachInStart, HeadReachInEnd, medial) * (1f - behind);
            prot += headReach * HeadReachProtractDeg;

            // Rotate shoulder backward when arm is raised high enough
            if (elevation > RetractionStartDeg) prot += (RetractionSlope * elevation + RetractionIntercept) * RetractionShare;

            elev = Mathf.Clamp(elev * i.ElevationFactor, -MaxElbowDeg, MaxElbowDeg);
            prot = Mathf.Clamp(prot * i.ProtractionFactor, -MaxElbowDeg, MaxElbowDeg);
            float twist = Mathf.Clamp(behind * BehindTwistDeg, -MaxElbowDeg, MaxElbowDeg);

            Vector3 c0 = clavicle / clavLen, up = i.TorsoUp - c0 * Vector3.Dot(i.TorsoUp, c0), fwd = i.TorsoForward - c0 * Vector3.Dot(i.TorsoForward, c0);
            if (up.sqrMagnitude < sqrEpsilon || fwd.sqrMagnitude < sqrEpsilon)
            {
                return;
            }

            up.Normalize();
            fwd.Normalize();

            float e = elev * Mathf.Deg2Rad, p = prot * Mathf.Deg2Rad;
            Vector3 c1 = (c0 * Mathf.Cos(e) + up * Mathf.Sin(e)).normalized, c2 = (c1 * Mathf.Cos(p) + fwd * Mathf.Sin(p)).normalized;
            r.Delta = BasisQuaternionExt.FromToRotation(c0, c2);
            // Backward reach only: roll the shoulder about its own clavicle axis so the top tips forward (upper arm position is unchanged)
            if (Mathf.Abs(twist) > epsilon)
            {
                Vector3 rollAxis = Vector3.Dot(Vector3.Cross(up, fwd), c0) >= 0f ? c2 : -c2;
                r.Delta = Quaternion.AngleAxis(twist, rollAxis) * r.Delta;
            }
            r.ElevationDeg = elev;
            r.ProtractionDeg = prot;
            r.HumeralElevationDeg = elevation;
            r.ShrugDeg = shrug;
            r.ReachRatio = reach / armLen;
            r.Apply = true;
        }
    }
    public static class BasisShoulderBlendCore
    {
        public const float DefaultBlendTime = 0.25f;
        public static float Step(float blend, float target, float dt, float blendTime) => blendTime <= 0f ? target : Mathf.MoveTowards(blend, target, Mathf.Max(dt, 0f) / blendTime);
        public static Quaternion Blend(Quaternion fallback, Quaternion tracked, float blend) => blend <= 0f ? fallback : blend >= 1f ? tracked : Quaternion.Slerp(fallback, tracked, blend);
    }
}
