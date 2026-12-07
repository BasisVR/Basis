using System.Collections.Generic;
using UnityEngine;

namespace HVR.Freehand.Internal
{
    // A stand-in for the local player's avatar (FreehandPlayers.Fake): its bones are plain transforms.
    internal sealed class FakeRig : IFreehandRig
    {
        internal Animator Animator;   // only its identity is used: a new one means a new avatar
        internal float Scale = 1f;
        internal readonly Dictionary<HumanBodyBones, Transform> Bones = new Dictionary<HumanBodyBones, Transform>();

        Animator IFreehandRig.Animator => Animator;
        float IFreehandRig.Scale => Scale;
        Transform IFreehandRig.Bone(HumanBodyBones bone) => Bones.TryGetValue(bone, out Transform t) ? t : null;
    }
}
