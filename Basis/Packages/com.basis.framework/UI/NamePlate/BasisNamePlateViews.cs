using Unity.Scripting.LifecycleManagement;
using System.Collections.Generic;
using UnityEngine;

namespace Basis.Scripts.UI.NamePlate
{
    /// <summary>
    /// Shows or hides every nameplate for one camera, around that camera's own draw. The names share the
    /// UI layer with other world panels, so a camera's mask cannot tell them apart; <see cref="Begin"/>
    /// does it for the few renderers there are and <see cref="End"/> puts them back. A camera that asks
    /// for what its mask already gives costs nothing.
    /// </summary>
    [AutoStaticsCleanup]
    public static partial class BasisNamePlateViews
    {
        private struct Plate
        {
            public Renderer Renderer;
            /// <summary>What turns to face the viewer, or null when the renderer's own shader does it.</summary>
            public Transform Facing;
            /// <summary>Whether it is sized by distance (<see cref="BasisNamePlateDistance"/>).</summary>
            public bool Sized;
        }

        private struct Changed
        {
            public Renderer Renderer;
            public Transform Facing;
            public Vector3 Position;
            public Quaternion Rotation;
            public Vector3 Scale;
            public int Layer;
            public bool Hidden;
        }

        private const int FirstPrune = 64;
        private static readonly List<Plate> plates = new(FirstPrune);
        private static readonly List<Changed> changed = new(16);
        private static int pruneAt = FirstPrune;

        /// <summary>A camera's own state is in place and <see cref="End"/> is still owed.</summary>
        public static bool Active { get; private set; }

        internal static void Register(Renderer renderer, Transform facing, bool sized)
        {
            if (plates.Count >= pruneAt)
            {
                plates.RemoveAll(plate => plate.Renderer == null);
                pruneAt = Mathf.Max(FirstPrune, plates.Count * 2);
            }
            plates.Add(new Plate { Renderer = renderer, Facing = facing, Sized = sized });
        }

        /// <summary>Call right before <paramref name="view"/> is culled; pair with <see cref="End"/>.</summary>
        public static void Begin(Camera view, bool show)
        {
            if (Active)
            {
                End();
            }

            int mask = view.cullingMask;
            if (!show)
            {
                Hide(mask);
                return;
            }
            if (mask == 0)
            {
                return;
            }

            Active = true;
            Transform viewer = view.transform;
            viewer.GetPositionAndRotation(out Vector3 position, out Quaternion rotation);
            BasisGlobalNamePlateRenderer.BeginView(position, rotation * Vector3.forward);

            BasisNamePlateDistance distance = BasisNamePlateDistance.Current();
            int seen = 0;
            while ((mask & (1 << seen)) == 0)
            {
                seen++;
            }

            for (int Index = plates.Count - 1; Index >= 0; Index--)
            {
                Plate plate = plates[Index];
                if (!IsDrawn(plate.Renderer, Index))
                {
                    continue;
                }

                GameObject host = plate.Renderer.gameObject;
                Changed change = new Changed { Renderer = plate.Renderer, Layer = host.layer };
                if ((mask & (1 << change.Layer)) == 0)
                {
                    host.layer = seen;
                }
                if (plate.Facing != null)
                {
                    plate.Facing.GetPositionAndRotation(out Vector3 at, out change.Rotation);
                    change.Facing = plate.Facing;
                    change.Position = at;
                    change.Scale = plate.Facing.localScale;
                    if (plate.Sized)
                    {
                        at.y -= BasisNamePlateAnchorMath.PanelHalfHeightUnits * change.Scale.y;
                        at = distance.Place(at, position, out float scale, out _);
                        plate.Facing.localScale = new Vector3(scale, scale, scale);
                    }
                    Vector3 toViewer = position - at;
                    Quaternion facing = toViewer.x * toViewer.x + toViewer.z * toViewer.z > 1e-10f
                        ? Quaternion.Euler(0f, Mathf.Atan2(toViewer.x, toViewer.z) * Mathf.Rad2Deg, 0f)
                        : change.Rotation;
                    plate.Facing.SetPositionAndRotation(at, facing);
                }
                changed.Add(change);
            }
        }

        /// <summary>Gives every other camera the names back as they were.</summary>
        public static void End()
        {
            if (!Active)
            {
                return;
            }
            Active = false;
            BasisGlobalNamePlateRenderer.EndView();

            // Newest first: two renderers of one plate share what they face, and the first holds the original.
            for (int Index = changed.Count - 1; Index >= 0; Index--)
            {
                Changed change = changed[Index];
                if (change.Renderer == null)
                {
                    continue;
                }
                if (change.Hidden)
                {
                    change.Renderer.forceRenderingOff = false;
                    continue;
                }
                GameObject host = change.Renderer.gameObject;
                if (host.layer != change.Layer)
                {
                    host.layer = change.Layer;
                }
                if (change.Facing != null)
                {
                    change.Facing.SetPositionAndRotation(change.Position, change.Rotation);
                    change.Facing.localScale = change.Scale;
                }
            }
            changed.Clear();
        }

        private static void Hide(int mask)
        {
            for (int Index = plates.Count - 1; Index >= 0; Index--)
            {
                Renderer renderer = plates[Index].Renderer;
                if (!IsDrawn(renderer, Index) || (mask & (1 << renderer.gameObject.layer)) == 0)
                {
                    continue;
                }
                renderer.forceRenderingOff = true;
                changed.Add(new Changed { Renderer = renderer, Hidden = true });
                Active = true;
            }
        }

        private static bool IsDrawn(Renderer renderer, int index)
        {
            if (renderer == null)
            {
                plates.RemoveAt(index);
                return false;
            }
            return renderer.enabled && !renderer.forceRenderingOff && renderer.gameObject.activeInHierarchy;
        }
    }
}
