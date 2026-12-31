using Unity.Scripting.LifecycleManagement;
using System.Collections.Generic;
using Basis.Scripts.Drivers;
using UnityEngine;

namespace Basis.BasisUI
{
    [NoAutoStaticsCleanup]
    public static class SettingsProviderBottleneckHints
    {
        private struct Hint
        {
            public PanelElementDescriptor Page;
            public PanelElementDescriptor Element;
            public BasisPanelTint.Handle Tint;
            public BasisFrameCostSide Side;
            public float Strength;
        }

        private static readonly List<Hint> Lit = new();
        private static readonly List<PanelComponent> Walk = new();
        private static readonly List<PanelElementDescriptor> Order = new();
        private static readonly Dictionary<PanelElementDescriptor, BasisFrameCostSide> Marked = new();
        private static readonly HashSet<PanelElementDescriptor> Headers = new();
        private static readonly List<PanelSectionToggle> Sections = new();

        private static Dictionary<string, BasisFrameCostSide> _table;
        private static BasisFrameCostSide _shown = BasisFrameCostSide.None;

        public static BasisFrameCostSide SideFor(BasisFrameBottleneckKind kind)
        {
            switch (kind)
            {
                case BasisFrameBottleneckKind.Cpu: return BasisFrameCostSide.Cpu;
                case BasisFrameBottleneckKind.Gpu: return BasisFrameCostSide.Gpu;
                default: return BasisFrameCostSide.None;
            }
        }

        public static void Mark(PanelElementDescriptor element, BasisFrameCostSide side)
        {
            if (element == null || side == BasisFrameCostSide.None)
            {
                return;
            }

            if (Marked.TryGetValue(element, out BasisFrameCostSide already))
            {
                Marked[element] = already | side;
                return;
            }

            Marked[element] = side;
            Order.Add(element);
        }

        public static void Mark(PanelComponent component, BasisFrameCostSide side)
        {
            Mark(component != null ? component.Descriptor : null, side);
        }

        public static void Bind(PanelElementDescriptor page)
        {
            _shown = BasisFrameCostSide.None;

            if (page == null)
            {
                Lit.Clear();
                Forget();
                return;
            }

            Drop(page);

            Collect(page);
            LightMarked(page);
            Forget();

            Show(SettingsProviderFrameBottleneck.Verdict, false);
        }

        /// <summary>Rows of a section on a bound page were just made. They join the page's hints, lit if it is showing any.</summary>
        internal static void RowsMade(PanelSectionToggle section)
        {
            PanelElementDescriptor page = null;
            for (int index = 0; index < Lit.Count && page == null; index++)
            {
                PanelElementDescriptor owner = Lit[index].Page;
                if (owner != null && section.transform.IsChildOf(owner.transform))
                {
                    page = owner;
                }
            }
            if (page == null)
            {
                return;
            }

            Collect(page);
            for (int index = 0; index < Lit.Count; index++)
            {
                if (ReferenceEquals(Lit[index].Page, page) && Lit[index].Element != null)
                {
                    Marked.Remove(Lit[index].Element);
                }
            }

            int first = Lit.Count;
            LightMarked(page);
            for (int index = first; index < Lit.Count; index++)
            {
                if ((Lit[index].Side & _shown) != 0)
                {
                    BasisPanelTint.Apply(Lit[index].Tint, BasisPanelTint.Hint, Lit[index].Strength, false);
                }
            }
            Forget();
        }

        private static void Collect(PanelElementDescriptor page)
        {
            CollectBoundControls(page.ContentParent);
            CollectSections(page.ContentParent);
            CollectUnmadeSections(page.ContentParent);
        }

        private static void LightMarked(PanelElementDescriptor page)
        {
            for (int index = 0; index < Order.Count; index++)
            {
                PanelElementDescriptor element = Order[index];
                if (element == null || !Marked.TryGetValue(element, out BasisFrameCostSide side))
                {
                    continue;
                }

                Lit.Add(new Hint
                {
                    Page = page,
                    Element = element,
                    Tint = BasisPanelTint.Capture(element),
                    Side = side,
                    Strength = Headers.Contains(element) ? 0f : BasisPanelTint.Strength
                });
            }
        }

        /// <summary>The player opened a section. If its header is lit, that goes on to the first of the settings it is lit for.</summary>
        internal static void HeaderOpened(PanelSectionToggle section)
        {
            if (_shown == BasisFrameCostSide.None || !TryGetLit(section.Descriptor, out PanelElementDescriptor page))
            {
                return;
            }

            PanelComponent row = FirstLit(section);
            if (row != null)
            {
                SettingsProviderBottleneckLinks.Reveal(page.ContentParent, candidate => ReferenceEquals(candidate, row));
            }
        }

        private static bool TryGetLit(PanelElementDescriptor element, out PanelElementDescriptor page)
        {
            for (int index = 0; index < Lit.Count; index++)
            {
                if (ReferenceEquals(Lit[index].Element, element) && (Lit[index].Side & _shown) != 0)
                {
                    page = Lit[index].Page;
                    return page != null;
                }
            }
            page = null;
            return false;
        }

        private static PanelComponent FirstLit(PanelSectionToggle section)
        {
            // The first lit row may be one of those that would only come over the next frames.
            while (section.BuildDeferredContent())
            {
            }

            List<Transform> boxes = new();
            List<PanelSectionToggle> nested = new();
            section.GetContentContainers(boxes);
            for (int box = 0; box < boxes.Count; box++)
            {
                PanelComponent[] rows = boxes[box].GetComponentsInChildren<PanelComponent>(true);
                for (int index = 0; index < rows.Length; index++)
                {
                    PanelComponent row = rows[index];
                    if (!row.gameObject.activeSelf || !ReferenceEquals(PanelSectionToggle.GetOwningSection(row.transform), section) || !TryGetLit(row.Descriptor, out _))
                    {
                        continue;
                    }
                    if (row is PanelSectionToggle inner)
                    {
                        nested.Add(inner);
                    }
                    else if (row.IsInteractable)
                    {
                        return row;
                    }
                }
            }

            PanelComponent found = null;
            for (int index = 0; index < nested.Count && found == null; index++)
            {
                found = FirstLit(nested[index]);
            }
            return found;
        }

        public static void Release(PanelElementDescriptor page)
        {
            if (page == null)
            {
                Lit.Clear();
            }
            else if (!Drop(page))
            {
                return;
            }

            Forget();
            if (Lit.Count == 0)
            {
                _shown = BasisFrameCostSide.None;
            }
        }

        private static bool Drop(PanelElementDescriptor page)
        {
            bool dropped = false;
            for (int index = Lit.Count - 1; index >= 0; index--)
            {
                PanelElementDescriptor owner = Lit[index].Page;
                if (owner == null || ReferenceEquals(owner, page))
                {
                    Lit.RemoveAt(index);
                    dropped = true;
                }
            }
            return dropped;
        }

        private static void Forget()
        {
            Marked.Clear();
            Order.Clear();
            Headers.Clear();
        }

        public static void Show(BasisFrameBottleneckKind kind)
        {
            Show(kind, true);
        }

        private static void Show(BasisFrameBottleneckKind kind, bool animate)
        {
            BasisFrameCostSide side = SideFor(kind);
            if (side == _shown)
            {
                return;
            }
            _shown = side;

            for (int index = 0; index < Lit.Count; index++)
            {
                Hint hint = Lit[index];
                if (hint.Element == null)
                {
                    continue;
                }

                bool tween = animate && hint.Element.gameObject.activeInHierarchy;
                if (side != BasisFrameCostSide.None && (hint.Side & side) != 0)
                {
                    BasisPanelTint.Apply(hint.Tint, BasisPanelTint.Hint, hint.Strength, tween);
                }
                else
                {
                    BasisPanelTint.Clear(hint.Tint, tween);
                }
            }
        }

        private static void CollectBoundControls(RectTransform root)
        {
            if (root == null)
            {
                return;
            }

            _table ??= BuildTable();

            root.GetComponentsInChildren(true, Walk);
            for (int index = 0; index < Walk.Count; index++)
            {
                PanelComponent component = Walk[index];
                string key = component != null ? component.BoundSettingKey : null;
                if (string.IsNullOrEmpty(key) || !_table.TryGetValue(key, out BasisFrameCostSide side))
                {
                    continue;
                }

                Mark(component.Descriptor, side);
            }
            Walk.Clear();
        }

        private static void CollectSections(RectTransform root)
        {
            int rows = Order.Count;
            for (int index = 0; index < rows; index++)
            {
                PanelElementDescriptor element = Order[index];
                if (element == null)
                {
                    continue;
                }

                BasisFrameCostSide side = Marked[element];
                for (Transform step = element.transform; step != null; step = step.parent)
                {
                    if (step.TryGetComponent(out PanelSectionContentMarker marker) && marker.Owner != null)
                    {
                        PanelElementDescriptor header = marker.Owner.Descriptor;
                        if (header != null && !Marked.ContainsKey(header))
                        {
                            Headers.Add(header);
                        }

                        Mark(header, side);
                    }

                    if (ReferenceEquals(step, root))
                    {
                        break;
                    }
                }
            }
        }

        /// <summary>A section whose rows are not made yet says itself what they cost, so its header lights up all the same.</summary>
        private static void CollectUnmadeSections(RectTransform root)
        {
            root.GetComponentsInChildren(true, Sections);
            for (int index = 0; index < Sections.Count; index++)
            {
                PanelSectionToggle section = Sections[index];
                if (!section.HasDeferredContent || section.DeferredCost == BasisFrameCostSide.None)
                {
                    continue;
                }

                for (PanelSectionToggle step = section; step != null; step = PanelSectionToggle.GetOwningSection(step.transform))
                {
                    PanelElementDescriptor header = step.Descriptor;
                    if (header == null)
                    {
                        break;
                    }
                    if (!Marked.ContainsKey(header))
                    {
                        Headers.Add(header);
                    }
                    Mark(header, section.DeferredCost);
                }
            }
            Sections.Clear();
        }

        private static Dictionary<string, BasisFrameCostSide> BuildTable()
        {
            Dictionary<string, BasisFrameCostSide> table = new();

            Add(table, BasisFrameCostSide.Cpu,
                BasisSettingsDefaults.PoseLOD,
                BasisSettingsDefaults.LocalHeadBlendShapes,
                BasisSettingsDefaults.UsePerfLimitJiggleBones,
                BasisSettingsDefaults.MaxPerfJiggleBones,
                BasisSettingsDefaults.UsePerfLimitJiggleColliders,
                BasisSettingsDefaults.MaxPerfJiggleColliders,
                BasisSettingsDefaults.UsePerfLimitCloth,
                BasisSettingsDefaults.MaxPerfCloth,
                BasisSettingsDefaults.UsePerfLimitColliders,
                BasisSettingsDefaults.MaxPerfColliders,
                BasisSettingsDefaults.UsePerfLimitAnimators,
                BasisSettingsDefaults.MaxPerfAnimators,
                BasisSettingsDefaults.UsePerfLimitBones,
                BasisSettingsDefaults.MaxPerfBones,
                BasisSettingsDefaults.UsePerfLimitCilboxBehaviours,
                BasisSettingsDefaults.MaxPerfCilboxBehaviours,
                BasisSettingsDefaults.UseJiggleCollisionFrustumCull,
                BasisSettingsDefaults.UseJiggleCollisionDistanceCull,
                BasisSettingsDefaults.UseJiggleColliderDistanceLod,
                BasisSettingsDefaults.JiggleCollisionCullDistance,
                BasisSettingsDefaults.JiggleCullFrustumExpansion,
                BasisSettingsDefaults.JiggleCullNearKeepRadius,
                BasisSettingsDefaults.JiggleBroadPhaseCellSize,
                BasisSettingsDefaults.JiggleColliderLodNearDistance,
                BasisSettingsDefaults.JiggleColliderLodMidDistance,
                BasisSettingsDefaults.JiggleColliderLodFarDistance);

            Add(table, BasisFrameCostSide.Gpu,
                BasisSettingsDefaults.Antialiasing,
                BasisSettingsDefaults.UpscalerQuality,
                BasisSettingsDefaults.DlssModel,
                BasisSettingsDefaults.RenderResolution,
                BasisSettingsDefaults.HDRSupport,
                BasisSettingsDefaults.FoveatedRendering,
                BasisSettingsDefaults.AvatarMeshLOD,
                BasisSettingsDefaults.GlobalMeshLOD,
                BasisSettingsDefaults.UseAvatarShadowLod,
                BasisSettingsDefaults.UseBloomOverride,
                BasisSettingsDefaults.BloomIntensity,
                BasisSettingsDefaults.UseVolumetricFogOverride,
                BasisSettingsDefaults.VolumetricFogDensity,
                BasisSettingsDefaults.VolumetricFogBakedAPV,
                BasisSettingsDefaults.VolumetricFogResolution,
                BasisSettingsDefaults.VolumetricFogMaxSteps,
                BasisSettingsDefaults.VolumetricFogBlurIterations,
                BasisSettingsDefaults.VolumetricFogTemporal,
                BasisSettingsDefaults.VolumetricFogFroxels,
                BasisSettingsDefaults.VolumetricFogAnalyticDepth,
                BasisSettingsDefaults.VolumetricFogScaleSteps,
                BasisSettingsDefaults.VolumetricFogSunTrims,
                BasisSettingsDefaults.VolumetricFogFroxelGrid,
                BasisSettingsDefaults.UseMotionBlurOverride,
                BasisSettingsDefaults.MotionBlurIntensity,
                BasisSettingsDefaults.MotionBlurClamp,
                BasisSettingsDefaults.MotionBlurQuality,
                BasisSettingsDefaults.MotionBlurMode,
                BasisSettingsDefaults.DevVariableRateShading,
                BasisSettingsDefaults.VrsFovealInnerRadius,
                BasisSettingsDefaults.VrsFovealOuterRadius,
                BasisSettingsDefaults.UsePerfLimitTriangles,
                BasisSettingsDefaults.MaxPerfTriangles,
                BasisSettingsDefaults.UsePerfLimitTextureMemory,
                BasisSettingsDefaults.MaxPerfTextureMemoryMB,
                BasisSettingsDefaults.UsePerfLimitLights,
                BasisSettingsDefaults.MaxPerfLights);

            Add(table, BasisFrameCostSide.Both,
                BasisSettingsDefaults.AvatarRange,
                BasisSettingsDefaults.UseMaxVisibleAvatars,
                BasisSettingsDefaults.MaxVisibleAvatars,
                BasisSettingsDefaults.QualityLevel,
                BasisSettingsDefaults.ShadowQuality,
                BasisSettingsDefaults.FieldOfView,
                BasisSettingsDefaults.UseAvatarSkinLod,
                BasisSettingsDefaults.UseAvatarVisibilityCull,
                BasisSettingsDefaults.UseGpuOcclusionCulling,
                BasisSettingsDefaults.UseMirrorQualityOverride,
                BasisSettingsDefaults.MirrorQuality,
                BasisSettingsDefaults.UseCameraClipOverride,
                BasisSettingsDefaults.CameraClipNear,
                BasisSettingsDefaults.CameraClipFar,
                BasisSettingsDefaults.NPEnabled,
                BasisSettingsDefaults.NPMenuOnly,
                BasisSettingsDefaults.NPHoverMenuOnly,
                BasisSettingsDefaults.UsePerfLimitSkinnedMeshes,
                BasisSettingsDefaults.MaxPerfSkinnedMeshes,
                BasisSettingsDefaults.UsePerfLimitBasicMeshes,
                BasisSettingsDefaults.MaxPerfBasicMeshes,
                BasisSettingsDefaults.UsePerfLimitMaterialSlots,
                BasisSettingsDefaults.MaxPerfMaterialSlots,
                BasisSettingsDefaults.UsePerfLimitParticleSystems,
                BasisSettingsDefaults.MaxPerfParticleSystems,
                BasisSettingsDefaults.UsePerfLimitTrailRenderers,
                BasisSettingsDefaults.MaxPerfTrailRenderers,
                BasisSettingsDefaults.UsePerfLimitLineRenderers,
                BasisSettingsDefaults.MaxPerfLineRenderers,
                BasisSettingsDefaults.UsePerfLimitBoundsSize,
                BasisSettingsDefaults.MaxPerfBoundsSize);

            return table;
        }

        private static void Add(Dictionary<string, BasisFrameCostSide> table, BasisFrameCostSide side,
            params IBasisSettingsBinding[] bindings)
        {
            for (int index = 0; index < bindings.Length; index++)
            {
                string key = bindings[index]?.BindingKey;
                if (!string.IsNullOrEmpty(key))
                {
                    table[key] = side;
                }
            }
        }
    }
}
