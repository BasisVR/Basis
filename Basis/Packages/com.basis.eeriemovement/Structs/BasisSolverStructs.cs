using System.Runtime.CompilerServices;
using Basis.Scripts.Common;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Profiling;
using UnityEngine;
using System;
using Unity.Mathematics;
namespace Basis.IK
{
    public struct BasisArmState
    {
        public float SwivelDeg, ReachRatio, ElbowDeg, HumeralDeg, PronationDeg, WristFlexDeg, WristDevDeg, ShoulderBlend, UpperPoleDeg, HandRollDeg, HandTwistDeg, UpperRollDeg;
        public Vector3 LastTarget, LastAxis, ElbowDir, PriorDir, HintPosition, ConstrainedHintPosition;
        public Quaternion ShoulderHold;
        public bool Seeded, ShoulderHeld, PoleSeeded, TwistSeeded, ShoulderPosed;
    }
    public struct BasisLegSlotState
    {
        public Vector3 KneeDir, PoleDir, ConstrainedHintPosition;
    }
    public struct BasisIKGizmoDraw
    {
        public Vector3 A, B;
        public uint Color;
        public float Size;
        public byte Stage;
        public BasisIKGizmoKind Kind;
    }
    public struct BasisIKGizmoLabel
    {
        public Vector3 Position;
        public uint Color;
        public byte Stage;
        public FixedString64Bytes Text;
    }
}
