using Unity.Scripting.LifecycleManagement;
using Basis.BasisUI;
using Basis.Scripts.BasisSdk.Interactions;
using Basis.Scripts.Settings;
using UnityEngine;

namespace Basis.Scripts.UI
{
    /// <summary>
    /// The user-configurable width and colours of the pointers. Width drives them all; the pointer on
    /// menus takes <see cref="BasisSettingsDefaults.RaycastLineColor"/> and the one on things in the
    /// world <see cref="BasisSettingsDefaults.PickupLineColor"/>. An unset colour leaves the choice to
    /// the kind of target. Re-applied on every settings change.
    /// </summary>
    [AutoStaticsCleanup]
    public static partial class BasisRaycastLineCustomization
    {
        public static Color? UiLineColor;
        public static Color? InteractionLineColor;

        [RuntimeInitializeOnLoadMethod]
        private static void Initialize()
        {
            BasisSettingsSystem.OnSettingsFinishedChanges -= Apply;
            BasisSettingsSystem.OnSettingsFinishedChanges += Apply;
        }

        public static void Apply()
        {
            BasisPlayerInteract.interactLineWidth = BasisSettingsDefaults.RaycastLineWidth.RawValue;
            UiLineColor = ParseColor(BasisSettingsDefaults.RaycastLineColor.RawValue);
            InteractionLineColor = ParseColor(BasisSettingsDefaults.PickupLineColor.RawValue);
        }

        public static void PreviewWidth(float width)
        {
            BasisPlayerInteract.interactLineWidth = width;
        }

        public static void PreviewUiLineColor(Color? color)
        {
            UiLineColor = color;
        }

        public static void PreviewInteractionLineColor(Color? color)
        {
            InteractionLineColor = color;
        }

        public static Color? ParseColor(string hex)
        {
            if (string.IsNullOrEmpty(hex))
            {
                return null;
            }
            if (!hex.StartsWith("#"))
            {
                hex = "#" + hex;
            }
            return ColorUtility.TryParseHtmlString(hex, out Color color) ? color : (Color?)null;
        }
    }
}
