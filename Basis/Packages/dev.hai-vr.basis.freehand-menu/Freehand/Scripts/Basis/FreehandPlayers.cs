using System.Collections.Generic;
using Basis.Scripts.BasisSdk;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Networking.NetworkedAvatar;
using UnityEngine;

namespace HVR.Freehand.Internal
{
    // Direct call into Basis (replaces BasisPlayersShim.Local and GetAvatarScale).
    internal static class FreehandPlayers
    {
        internal static BasisLocalPlayer Local => BasisLocalPlayer.Instance;

        /// <summary>Humanoid scale of the worn avatar, 1 at default height; 0 when no avatar is loaded.</summary>
        private static float GetAvatarScale(BasisPlayer player)
        {
            BasisAvatar avatar = player != null ? player.BasisAvatar : null;
            return avatar != null && avatar.IsReady ? avatar.HumanScale : 0f;
        }

        // Tests only: a stand-in for the local player's avatar (its bones are plain transforms).
        internal sealed class FakeRig
        {
            internal Animator Animator;   // only its identity is used: a new one means a new avatar
            internal float Scale = 1f;
            internal readonly Dictionary<HumanBodyBones, Transform> Bones = new Dictionary<HumanBodyBones, Transform>();
        }

        internal static FakeRig Fake;

        /// <summary>The animator of the local player's avatar (null when there is none) and the avatar's scale (0 when unknown).</summary>
        internal static Animator LocalAnimator(out float scale)
        {
            if (Fake != null)
            {
                scale = Fake.Scale;
                return Fake.Animator;
            }
            scale = 0f;
            BasisLocalPlayer p = Local;
            if (p == null) return null;
            BasisAvatar av = p.BasisAvatar;
            if (av == null) return null;
            Animator an = av.Animator;
            if (an == null) return null;
            scale = GetAvatarScale(p);
            return an;
        }

        // Tests only: objects that stand for avatars (instead of BasisAvatar components), and the one the local player wears.
        internal static List<Transform> FakeAvatars;
        internal static Transform FakeWorn;

        /// <summary>The avatar an object is part of (its BasisAvatar, or with FakeAvatars the fake avatar above it), null when it is in none.</summary>
        internal static Component AvatarOf(Component c)
        {
            if (c == null) return null;
            if (FakeAvatars != null)
            {
                for (Transform t = c.transform; t != null; t = t.parent) if (FakeAvatars.Contains(t)) return t;
                return null;
            }
            return c.GetComponentInParent<BasisAvatar>(true);
        }

        /// <summary>True when the local player wears this avatar (as Basis' script permissions decide it: the local player's avatar, or the avatar linked to the local player).</summary>
        internal static bool WornLocally(Component avatar)
        {
            if (avatar == null) return false;
            if (FakeAvatars != null) return avatar == FakeWorn;
            BasisLocalPlayer p = Local;
            if (p != null && ReferenceEquals(p.BasisAvatar, avatar)) return true;
            BasisNetworkPlayer local = BasisNetworkPlayer.LocalPlayer;
            return local != null && avatar is BasisAvatar a && a.TryGetLinkedPlayer(out ushort id) && id == local.playerId;
        }

        /// <summary>A humanoid bone of the local avatar (null when it has none).</summary>
        internal static Transform Bone(Animator animator, HumanBodyBones bone)
        {
            if (Fake != null) return Fake.Bones.TryGetValue(bone, out Transform t) ? t : null;
            return animator != null ? animator.GetBoneTransform(bone) : null;
        }
    }
}
