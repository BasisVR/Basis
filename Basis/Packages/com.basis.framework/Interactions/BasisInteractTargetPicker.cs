using UnityEngine;

namespace Basis.Scripts.BasisSdk.Interactions
{

    /// <summary>
    /// Chooses which interactable a hand takes when the pointer ray and the proximity bubble disagree.
    /// Pure geometry with no scene, player or network dependency so the rules can be tested directly.
    ///
    /// Three bands, in order:
    ///
    /// • <b>InHand</b> — inside the object's own grab radius of the hand bone. Closing your hand on a
    ///   prop takes it no matter where you are pointing, in any direction.
    ///
    /// • <b>Aimed</b> — inside a narrow cone about the pointer ray. Scored by how centred the candidate
    ///   is in the cone, with depth only as a light tiebreak, so the prop being pointed at wins over a
    ///   nearer one that merely sits close to the ray.
    ///
    /// • <b>Nearby</b> — within reach, off-aim, and not behind the hand. Preserves loose bubble grabbing
    ///   for props beside the hand while keeping them behind anything actually aimed at.
    ///
    /// Bands and scores describe a single frame. <see cref="BasisTargetFocus"/> turns them into a target
    /// that stays put over time.
    /// </summary>
    public static class BasisInteractTargetPicker
    {
        /// <summary>Half angle of the aim cone.</summary>
        public const float AimConeHalfAngleDegrees = 4.5f;

        /// <summary>
        /// Floor on the aim cone radius as a share of the reach radius, so candidates right at the hand
        /// are still aimable and the floor follows avatar scale.
        /// </summary>
        public const float AimConeMinReachShare = 0.1f;

        /// <summary>How much depth in metres counts against an aimed candidate, relative to a full cone off centre.</summary>
        public const float DepthWeight = 0.02f;

        /// <summary>How much wider the bands are for the target already held or hovered.</summary>
        public const float StickyScale = 1.4f;

        /// <summary>
        /// How much wider the bands are for the target that was lit as the squeeze began. Closing the
        /// hand swings the pointer by several degrees.
        /// </summary>
        public const float PressScale = 2f;

        /// <summary>
        /// Lowest cosine between the aim and an off-aim candidate for it to count as nearby. Slightly
        /// below zero, so props level with the hand still qualify and props behind it do not.
        /// </summary>
        public const float NearbyMinFacing = -0.2f;

        private const float InHandStrength = 4f;
        private const float DirectStrength = 3f;
        private const float AimedStrength = 2f;
        private const float AimedStrengthSpan = 0.75f;
        private const float NearbyStrength = 0.1f;

        private static readonly float AimConeSlope = Mathf.Tan(AimConeHalfAngleDegrees * Mathf.Deg2Rad);

        /// <summary>Radius of the aim cone at a given depth along the ray.</summary>
        public static float AimConeRadius(float distanceAlongAim, float reachRadius, float scale)
        {
            float spread = distanceAlongAim > 0f ? distanceAlongAim * AimConeSlope : 0f;
            return Mathf.Max(reachRadius * AimConeMinReachShare, spread) * Mathf.Max(scale, 0f);
        }

        /// <summary>
        /// Bands and scores one candidate point. Lower band wins first, then lower score.
        /// </summary>
        public static BasisInteractReach Classify(
            Vector3 point,
            Vector3 aimOrigin,
            Vector3 aimDirection,
            Vector3 handPosition,
            float grabRadius,
            float reachRadius,
            float scale,
            out float score)
        {
            score = float.MaxValue;
            scale = Mathf.Max(scale, 0f);

            float handDistance = Vector3.Distance(point, handPosition);
            if (handDistance <= grabRadius * scale)
            {
                score = handDistance;
                return BasisInteractReach.InHand;
            }

            Vector3 direction = aimDirection.sqrMagnitude > 1e-10f ? aimDirection.normalized : Vector3.forward;
            Vector3 toPoint = point - aimOrigin;
            float alongAim = Vector3.Dot(toPoint, direction);
            if (alongAim >= 0f)
            {
                float offAxis = Vector3.Distance(toPoint, direction * alongAim);
                float radius = AimConeRadius(alongAim, reachRadius, 1f);
                if (offAxis <= radius * scale)
                {
                    score = (radius > 0f ? offAxis / radius : 0f) + alongAim * DepthWeight;
                    return BasisInteractReach.Aimed;
                }
            }

            if (handDistance <= reachRadius * scale)
            {
                float facing = Vector3.Dot(point - handPosition, direction) / handDistance;
                if (facing >= NearbyMinFacing)
                {
                    score = handDistance * (1.5f - 0.5f * facing);
                    return BasisInteractReach.Nearby;
                }
            }

            return BasisInteractReach.None;
        }

        /// <summary>
        /// Folds a band and its score into one number, higher being the stronger claim, so claims from
        /// different bands can be compared and smoothed over time. The bands never overlap.
        /// </summary>
        /// <param name="direct">Whether the pointer ray itself lands on the candidate.</param>
        public static float Strength(BasisInteractReach reach, float score, float grabRadius, float reachRadius, bool direct)
        {
            switch (reach)
            {
                case BasisInteractReach.InHand:
                    return InHandStrength + Closeness(score, grabRadius);
                case BasisInteractReach.Aimed:
                    return direct ? DirectStrength : AimedStrength + AimedStrengthSpan * Closeness(score, 1f);
                case BasisInteractReach.Nearby:
                    return NearbyStrength + Closeness(score, reachRadius * 1.6f);
                default:
                    return 0f;
            }
        }

        private static float Closeness(float score, float limit)
        {
            return limit > 0f ? 1f - Mathf.Clamp01(score / limit) : 0f;
        }
    }
}
