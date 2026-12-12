using UnityEngine;
namespace Basis.IK
{
    public static class BasisCrouchOffsetCore
    {
        const float sqrEpsilon = 1e-8f, epsilon = 1e-5f;
        // Head drop as a fraction of standing head height: the lean starts at StartDepth and is fully applied by FullDepth.
        public const float StartDepth = 0.1f, FullDepth = 0.5f;
        // Max horizontal hip setback as a fraction of the head-to-hips distance.
        public const float MaxSetback = 0.6f;
        // Fraction of MaxSetback where the soft cap starts easing in. Lower is a gentler approach to the limit.
        public const float SoftCapKnee = 0.6f;
        // How far the pelvis tips forward (degrees) at full crouch lean.
        public const float HipTiltDeg = 15f;
        public static void Solve(in BasisCrouchOffsetInput i, out BasisCrouchOffsetResult r)
        {
            r = default;
            r.HipsPos = i.HipsPos;
            r.HipsRot = i.HipsRot;
            if (i.Factor <= 0f || i.StandingHeadHeight <= epsilon || i.RestDist <= epsilon)
            {
                return;
            }

            // 0 above StartDepth, eases in to 1 at FullDepth.
            float t = BasisArmSolveCore.Smoothstep(StartDepth, FullDepth, i.CrouchDepth / i.StandingHeadHeight);
            if (t <= 0f)
            {
                return;
            }
            float setback = t * MaxSetback * i.RestDist * i.Factor;

            Vector3 up = i.PlayerUp.sqrMagnitude < sqrEpsilon ? Vector3.up : i.PlayerUp.normalized;
            Quaternion hipsAnat = i.HipsRot;
            float bindSq = i.Bind.x * i.Bind.x + i.Bind.y * i.Bind.y + i.Bind.z * i.Bind.z + i.Bind.w * i.Bind.w;
            if (bindSq > 0.5f)
            {
                Quaternion invBind = new Quaternion(-i.Bind.x, -i.Bind.y, -i.Bind.z, i.Bind.w);
                hipsAnat = i.HipsRot * invBind;
            }

            Vector3 forward = hipsAnat * Vector3.forward;
            forward -= up * Vector3.Dot(forward, up);
            if (forward.sqrMagnitude < sqrEpsilon)
            {
                return;
            }

            // Push the hips back, then keep them on the spine-length sphere under the head so the spine doesn't stretch.
            Vector3 horizontal = Vector3.ProjectOnPlane(i.HipsPos - i.HeadTargetPos, up) - forward.normalized * setback;
            // Soft cap: passes through below the knee, then eases into the max instead of stopping dead.
            float horizMag = horizontal.magnitude, horizCap = MaxSetback * i.RestDist, knee = horizCap * SoftCapKnee;
            if (horizMag > knee)
            {
                float soft = horizCap - knee, capped = knee + soft * (1f - Mathf.Exp(-(horizMag - knee) / soft));
                horizontal *= capped / horizMag;
                horizMag = capped;
            }
            float sphereDrop = Mathf.Sqrt(Mathf.Max(i.RestDist * i.RestDist - horizMag * horizMag, 0f));
            float drop = Mathf.Lerp(Vector3.Dot(i.HeadTargetPos - i.HipsPos, up), sphereDrop, t);

            r.Applied = true;
            r.SetbackMeters = setback;
            r.LeanDeg = Mathf.Atan2(horizMag, drop) * Mathf.Rad2Deg;
            r.HipsPos = i.HeadTargetPos + horizontal - up * drop;

            // Tip the pelvis forward a little with the lean so the spine isn't doing all the bending.
            Vector3 right = Vector3.Cross(up, forward.normalized);
            r.HipsRot = Quaternion.AngleAxis(t * HipTiltDeg * i.Factor, right) * i.HipsRot;
        }
    }
}
