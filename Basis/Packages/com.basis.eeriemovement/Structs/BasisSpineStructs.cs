using UnityEngine;
namespace Basis.IK
{
    public struct BasisSpineRom
    {
        public float FlexDeg, ExtDeg, LatDeg, AxialDeg;
        public BasisSpineRom(float flexDeg, float extDeg, float latDeg, float axialDeg)
        {
            FlexDeg = flexDeg;
            ExtDeg = extDeg;
            LatDeg = latDeg;
            AxialDeg = axialDeg;
        }
    }
    public struct BasisSpineRestFrame
    {
        public Quaternion RestLocalRot;
        public Vector3 Right, Up, Forward;
        public BasisSpineSegment Segment;
        public bool Valid;
    }
    public struct BasisSpineClampInfo
    {
        public bool SwingClamped, TwistClamped;
        public float FlexDeg, LatDeg, AxialDeg;
        public bool Touched => SwingClamped || TwistClamped;
    }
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
