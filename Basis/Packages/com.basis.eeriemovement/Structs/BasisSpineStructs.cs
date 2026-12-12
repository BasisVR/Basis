using UnityEngine;
namespace Basis.IK
{
    public struct BasisCrouchOffsetInput
    {
        public Vector3 HeadTargetPos, HipsPos;
        public Quaternion HipsRot, Bind;
        public Vector3 PlayerUp;
        public float Factor, RestDist, CrouchDepth, StandingHeadHeight;
    }
    public struct BasisCrouchOffsetResult
    {
        public Vector3 HipsPos;
        public Quaternion HipsRot;
        public bool Applied;
        public float SetbackMeters, LeanDeg;
    }
}
