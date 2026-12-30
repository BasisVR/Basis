using Basis.Scripts.Device_Management;
using Basis.Scripts.Drivers;
using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Basis.BasisUI
{
    /// <summary>
    /// The settings the performance section names and links to while one side holds the frame back: which ones for each side, the most
    /// effective first, and for each the row that is there to change. The rows themselves are lit by <see cref="SettingsProviderBottleneckHints"/>.
    /// </summary>
    [NoAutoStaticsCleanup]
    internal static class SettingsProviderBottleneckLinks
    {
        internal const int Listed = 6;

        /// <summary>A row a link can lead to, the name it goes by there, and the sections it is in.</summary>
        internal sealed class Target
        {
            public string Key;
            public string TitleKey;
            public string[] Sections;
            /// <summary>The page itself makes this row, though only once its section opens. Every other row is there or it is not.</summary>
            public bool Always;
            public Func<bool> When;
        }

        internal sealed class Link
        {
            /// <summary>What it is about costs nothing while this says no.</summary>
            public Func<bool> On;
            public Target[] Targets;
        }

        private const string Gfx = "settings.graphics.", Light = Gfx + "group.light", Avatars = Gfx + "group.avatars", Sharpness = Gfx + "group.sharpness";

        internal static readonly Link RenderScale = Row(BasisSettingsDefaults.RenderResolution, Gfx + "renderScale", null, Sharpness);
        internal static readonly Link Foveation = Row(BasisSettingsDefaults.FoveatedRendering, Gfx + "foveated", () => BasisDeviceManagement.IsCurrentModeVR(), Gfx + "group.headset");
        internal static readonly Link Shadows = Row(BasisSettingsDefaults.ShadowQuality, Gfx + "shadowQuality", null, Light);
        internal static readonly Link GlobalIllumination = Effect(() => BasisSettingsDefaults.UseGlobalIllumination.RawValue, Gfx + "gi.title",
            BasisSettingsDefaults.GlobalIlluminationQuality, Gfx + "gi.quality", BasisSettingsDefaults.UseGlobalIllumination);
        internal static readonly Link Reflections = Effect(() => BasisSettingsDefaults.GlobalIlluminationSpecular.RawValue, Gfx + "reflections.title",
            BasisSettingsDefaults.ReflectionsMode, Gfx + "reflections.mode", BasisSettingsDefaults.GlobalIlluminationSpecular);
        internal static readonly Link AmbientOcclusion = Effect(() => BasisSettingsDefaults.UseRayTracedAmbientOcclusion.RawValue, Gfx + "rtao.title",
            BasisSettingsDefaults.RayTracedAmbientOcclusionQuality, Gfx + "rtao.quality", BasisSettingsDefaults.UseRayTracedAmbientOcclusion);
        internal static readonly Link Antialiasing = Row(BasisSettingsDefaults.Antialiasing, Gfx + "antialiasing", null, Sharpness);
        internal static readonly Link Mirrors = Behind(() => BasisSettingsDefaults.UseMirrorQualityOverride.RawValue, BasisSettingsDefaults.MirrorQuality, Gfx + "mirrorResolution",
            BasisSettingsDefaults.UseMirrorQualityOverride, Gfx + "mirrorQuality.title", Light, Gfx + "mirrorQuality.title");
        internal static readonly Link Fog = new Link { Targets = new[] { new Target { Key = BasisSettingsDefaults.UseVolumetricFogOverride.BindingKey, TitleKey = Gfx + "fog.title", Sections = new[] { Light, Gfx + "fog.title" } } } };
        internal static readonly Link Quality = Row(BasisSettingsDefaults.QualityLevel, Gfx + "qualityLevel", null);
        internal static readonly Link WorldDetail = Row(BasisSettingsDefaults.GlobalMeshLOD, Gfx + "worldLod", null, Sharpness);
        internal static readonly Link AvatarDetail = Row(BasisSettingsDefaults.AvatarMeshLOD, Gfx + "avatarLod", null, Avatars);
        internal static readonly Link AvatarRange = Row(BasisSettingsDefaults.AvatarRange, "settings.general.avatarRange", null, Avatars);
        internal static readonly Link AvatarLimit = Behind(() => BasisSettingsDefaults.UseMaxVisibleAvatars.RawValue, BasisSettingsDefaults.MaxVisibleAvatars, "settings.general.maxAvatars",
            BasisSettingsDefaults.UseMaxVisibleAvatars, "settings.general.limitAvatars", Avatars);
        internal static readonly Link Jiggle = Row(BasisSettingsDefaults.UseJiggleColliderDistanceLod, Gfx + "group.jiggle", null, Avatars, Gfx + "group.jiggle");
        internal static readonly Link Poses = Row(BasisSettingsDefaults.PoseLOD, Gfx + "poseLod.bias", null, Avatars, SettingsProviderGraphicsRows.FineTune);
        internal static readonly Link AvatarCulling = Row(BasisSettingsDefaults.UseAvatarVisibilityCull, Gfx + "avatarVisibilityCull", null, Avatars, SettingsProviderGraphicsRows.FineTune);

        internal static readonly Link[] Gpu =
        {
            RenderScale, Foveation, Shadows, GlobalIllumination, Reflections, AmbientOcclusion, Antialiasing, Mirrors, Fog, Quality, WorldDetail, AvatarDetail
        };

        internal static readonly Link[] Cpu = { AvatarRange, AvatarLimit, Mirrors, Shadows, Jiggle, Quality, Poses, AvatarCulling };

        // Order must match BasisPerformanceGpuSegment.
        internal static readonly Link[] GpuParts = { Shadows, RenderScale, GlobalIllumination, Reflections, AmbientOcclusion, RenderScale, null };

        // Order must match BasisPerformanceCpuSegment.
        internal static readonly Link[] CpuParts = { null, null, null, null, null, Jiggle, null, null, null };

        private static readonly List<PanelComponent> Walk = new();

        internal static Link[] For(BasisFrameCostSide side)
        {
            switch (side)
            {
                case BasisFrameCostSide.Cpu: return Cpu;
                case BasisFrameCostSide.Gpu: return Gpu;
                default: return Array.Empty<Link>();
            }
        }

        /// <summary>Where a link leads now. False while the page has no row for it to change, or while what it is about is switched off.</summary>
        internal static bool TryFind(Link link, RectTransform page, out BasisSettingLinkList.Target found)
        {
            if (page != null && (link.On == null || link.On()))
            {
                Target target = FirstUsable(link, page);
                if (target != null)
                {
                    string name = BasisLocalization.Get(target.TitleKey);
                    found = new BasisSettingLinkList.Target(name, PathTo(target, name), () => GoTo(link, page));
                    return true;
                }
            }
            found = default;
            return false;
        }

        private static Target FirstUsable(Link link, RectTransform page)
        {
            for (int index = 0; index < link.Targets.Length; index++)
            {
                Target target = link.Targets[index];
                if ((target.When == null || target.When()) && IsUsable(target, page))
                {
                    return target;
                }
            }
            return null;
        }

        private static bool IsUsable(Target target, RectTransform page)
        {
            page.GetComponentsInChildren(true, Walk);
            PanelComponent row = Walk.Find(component => component.BoundSettingKey == target.Key);
            Walk.Clear();
            if (row == null)
            {
                return target.Always;
            }
            return row.IsInteractable && IsShown(row);
        }

        /// <summary>Whether opening the sections it is in is all it takes to see the row.</summary>
        internal static bool IsShown(PanelComponent row)
        {
            for (PanelComponent step = row; step != null; step = PanelSectionToggle.GetOwningSection(step.transform))
            {
                if (!step.gameObject.activeSelf)
                {
                    return false;
                }
            }
            return true;
        }

        private static string PathTo(Target target, string name)
        {
            string path = string.Empty, last = null;
            for (int index = 0; index < target.Sections.Length; index++)
            {
                last = BasisLocalization.Get(target.Sections[index]);
                path += (index > 0 ? BasisMenuLocation.PathSeparator : string.Empty) + last;
            }
            return last == null ? name : last == name ? path : path + BasisMenuLocation.PathSeparator + name;
        }

        // Asked again on the click: the row it named may have gone since, and its switch is then the one to go to.
        private static void GoTo(Link link, RectTransform page)
        {
            if (page == null)
            {
                return;
            }
            Target target = FirstUsable(link, page);
            if (target != null)
            {
                Reveal(page, row => row.BoundSettingKey == target.Key);
            }
        }

        /// <summary>Goes to a row of the open page as a search result does.</summary>
        internal static void Reveal(RectTransform page, Predicate<PanelComponent> match)
        {
            PanelComponent row = BasisPanelSearch.RevealControl(page, match);
            if (row != null)
            {
                _ = BasisMenuLocation.ShowControl(row);
            }
        }

        private static Link Row(IBasisSettingsBinding binding, string titleKey, Func<bool> when, params string[] sections)
        {
            return new Link { Targets = new[] { new Target { Key = binding.BindingKey, TitleKey = titleKey, Sections = sections, Always = true, When = when } } };
        }

        private static Link Effect(Func<bool> on, string titleKey, IBasisSettingsBinding cost, string costKey, IBasisSettingsBinding use)
        {
            string[] sections = { Light, titleKey };
            return new Link
            {
                On = on,
                Targets = new[]
                {
                    new Target { Key = cost.BindingKey, TitleKey = costKey, Sections = sections },
                    new Target { Key = use.BindingKey, TitleKey = titleKey, Sections = sections }
                }
            };
        }

        private static Link Behind(Func<bool> on, IBasisSettingsBinding amount, string amountKey, IBasisSettingsBinding use, string useKey, params string[] sections)
        {
            return new Link
            {
                Targets = new[]
                {
                    new Target { Key = amount.BindingKey, TitleKey = amountKey, Sections = sections, Always = true, When = on },
                    new Target { Key = use.BindingKey, TitleKey = useKey, Sections = sections, Always = true }
                }
            };
        }
    }
}
