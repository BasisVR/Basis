using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Jobs;
namespace Basis.IK
{
    public struct BasisNodPivotSettings
    {
        public float PriorWeight, MinPitchRangeDeg, MinFitQuality, MaxPivotSpreadMeters, MaxVerticalRangeMeters;
        public float3 MaxArm;
        public float Scale;
    }
    public struct BasisNodPivotResult
    {
        public float3 Arm;
        public bool Accepted;
        public float FitQuality, PitchRangeDeg, PivotSpreadMeters, VerticalRangeMeters;
    }
    public struct BasisSwivelFrame
    {
        public Vector3 Right, Up, Forward;
        public bool Valid;
    }
}
namespace Basis.Scripts.Drivers
{
    public struct BasisEuroVec3State
    {
        public bool xHasPrev, dxHasPrev;
        public float3 hatX, hatDx;
    }
    public struct BasisEuroQuatState
    {
        public bool hasPrev;
        public quaternion prev;
        public BasisEuroVec3State logVecState;
    }
}
