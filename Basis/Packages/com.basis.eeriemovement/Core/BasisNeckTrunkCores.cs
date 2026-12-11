using UnityEngine;
namespace Basis.IK
{
    public static class BasisNeckCueCore
    {
        const float sqrEpsilon = 1e-8f, epsilon = 1e-5f;
        public const float DefaultExtensionDamp = 0.65f;
        public static Vector3 Solve(Vector3 headTargetPos, Quaternion headWorldRot, Vector3 tposeHeadToNeckLocal, Vector3 playerUp, float extensionDamp)
        {
            return Solve(headTargetPos, headWorldRot, tposeHeadToNeckLocal, playerUp, extensionDamp, 0f);
        }
        public static Vector3 Solve(Vector3 headTargetPos, Quaternion headWorldRot, Vector3 tposeHeadToNeckLocal, Vector3 playerUp, float extensionDamp, float flexionDamp)
        {
            Vector3 lever = headWorldRot * tposeHeadToNeckLocal;

            if (lever.sqrMagnitude < sqrEpsilon)
            {
                return headTargetPos + lever;
            }

            Vector3 up = playerUp.sqrMagnitude < sqrEpsilon ? Vector3.up : playerUp.normalized;
            Vector3 gaze = headWorldRot * Vector3.forward;
            float upComp = Vector3.Dot(gaze, up);
            bool isExtension = upComp > 0f;
            float damp = Mathf.Clamp01(isExtension ? extensionDamp : flexionDamp);
            if (damp <= 0f)
            {
                return headTargetPos + lever;
            }

            Vector3 horiz = gaze - up * upComp;
            float horizMag = horiz.magnitude, pitchDeg = Mathf.Atan2(upComp, horizMag) * Mathf.Rad2Deg;
            Vector3 forwardAzimuth;
            if (horizMag > epsilon)
            {
                forwardAzimuth = horiz / horizMag;
            }
            else
            {

                Vector3 alt = headWorldRot * Vector3.up, altH = alt - up * Vector3.Dot(alt, up);
                if (altH.sqrMagnitude < sqrEpsilon)
                {
                    return headTargetPos + lever;
                }
                forwardAzimuth = isExtension ? -altH.normalized : altH.normalized;
            }

            Vector3 axis = Vector3.Cross(up, forwardAzimuth);
            if (axis.sqrMagnitude < sqrEpsilon)
            {
                return headTargetPos + lever;
            }
            axis.Normalize();

            Quaternion undo = BasisSpineAnatomyCore.AxisAngle(damp * pitchDeg, axis);
            return headTargetPos + undo * lever;
        }
    }
}
