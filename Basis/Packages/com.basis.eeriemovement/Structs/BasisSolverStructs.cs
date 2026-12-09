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
        public float SwivelDeg, SwitchTimer, PriorDeg, RawDeg, ReachRatio, ElbowDeg, HumeralDeg, PronationDeg, WristFlexDeg, WristDevDeg, Cost, ShoulderBlend, UpperPoleDeg, HandRollDeg, HandTwistDeg;
        public Vector3 LastTarget, LastAxis, ElbowDir, PriorDir, HintPosition, ConstrainedHintPosition;
        public Quaternion ShoulderHold;
        public bool Seeded, Switched, ShoulderHeld, PoleSeeded, TwistSeeded;
    }
    public struct BasisLegSlotState
    {
        public Vector3 KneeDir, PoleDir, ConstrainedHintPosition;
    }
    public struct BasisChestSpringState
    {
        public Vector3 Pos, Vel;
        public bool Seeded;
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
