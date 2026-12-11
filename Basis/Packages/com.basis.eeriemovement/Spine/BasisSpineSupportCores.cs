using UnityEngine;
namespace Basis.IK
{
    public static class BasisHeadPitchSwingCore
    {
        const float sqrEpsilon = 1e-10f;
        public static void Solve(float pitchDeg, float yawDeg, Vector3 eyeFromNeck, float strength, out Vector3 offset, out float forwardMeters)
        {
            offset = Vector3.zero;
            forwardMeters = 0f;

            float lever = eyeFromNeck.y, forwardRest = eyeFromNeck.z;

            if (!(lever * lever + forwardRest * forwardRest > sqrEpsilon)) return;
            if (!(pitchDeg > -180f && pitchDeg < 180f)) return;
            if (!(yawDeg > -720f && yawDeg < 720f)) return;
            if (!(strength > 0f)) return;

            float p = pitchDeg * Mathf.Deg2Rad, swung = lever * Mathf.Sin(p) + forwardRest * Mathf.Cos(p);
            float forward = (swung - forwardRest) * strength;

            if (!(forward > -4f && forward < 4f)) return;
            forward = Mathf.Clamp(forward, -1f, 1f);

            float yawRad = yawDeg * Mathf.Deg2Rad;
            Vector3 heading = new Vector3(Mathf.Sin(yawRad), 0f, Mathf.Cos(yawRad));

            forwardMeters = forward;
            offset = new Vector3(heading.x * forward, 0f, heading.z * forward);
        }
    }
}
