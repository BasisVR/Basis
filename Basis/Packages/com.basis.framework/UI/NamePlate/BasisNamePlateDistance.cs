using Unity.Mathematics;
using UnityEngine;

namespace Basis.Scripts.UI.NamePlate
{
    /// <summary>
    /// What distance does to a plate. It grows as you step back, but by less than you do, so a
    /// name is small in front of you and still readable across a room; further out it fades.
    /// Every job and script that places a plate asks here, so the drawn plate and the one that is pointed at agree.
    /// </summary>
    public struct BasisNamePlateDistance
    {
        /// <summary>Metres at which a plate has the size it was set to.</summary>
        private const float SetSizeAt = 3.5f;
        private const float Smallest = 0.45f, Largest = 2f;
        private const float QuietGone = 30f, TalkingGone = 45f;

        /// <summary>A plate unit in metres at <see cref="SetSizeAt"/>.</summary>
        public float BaseScale;
        /// <summary>The viewer's size, which every distance here goes by.</summary>
        public float Viewer;
        /// <summary>Where plates are taken down altogether, in metres.</summary>
        public float Range;

        public static BasisNamePlateDistance Current()
        {
            float range = Mathf.Sqrt(Mathf.Max(SMModuleDistanceBasedReductions.AvatarRange, 0f));
            return new BasisNamePlateDistance
            {
                BaseScale = BasisRemoteNamePlateDriver.PlateWorldScale(),
                Viewer = BasisRemoteNamePlateDriver.LocalViewerNamePlateScale(),
                Range = range > 1f ? range : 1000f,
            };
        }

        public readonly float ScaleAt(float distance)
        {
            return BaseScale * math.clamp(math.sqrt(math.max(distance, 0f) / (SetSizeAt * Viewer)), Smallest, Largest);
        }

        public readonly float OpacityAt(float distance, float talking)
        {
            float quiet = math.min(Range * 0.92f, QuietGone * Viewer);
            float loud = math.min(Range, TalkingGone * Viewer);
            float gone = math.lerp(quiet, math.max(quiet, loud), talking);
            return 1f - math.smoothstep(gone * 0.78f, gone, distance);
        }

        /// <summary>Where the middle of a plate goes when its bottom edge belongs at <paramref name="bottom"/>.</summary>
        public readonly float3 Place(float3 bottom, float3 viewer, out float scale, out float distance)
        {
            distance = math.distance(bottom, viewer);
            scale = ScaleAt(distance);
            bottom.y += BasisNamePlateAnchorMath.PanelHalfHeightUnits * scale;
            return bottom;
        }

        public static float Yaw(float3 from, float3 viewer)
        {
            float2 flat = viewer.xz - from.xz;
            return math.lengthsq(flat) > 1e-12f ? math.atan2(flat.x, flat.y) : 0f;
        }
    }
}
