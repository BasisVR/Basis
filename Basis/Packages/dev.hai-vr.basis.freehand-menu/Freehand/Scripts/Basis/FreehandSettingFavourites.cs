using Basis.BasisUI;
using UnityEngine;

namespace HVR.Freehand.Internal
{
    // Direct use of the Basis setting favourites (replaces BasisSettingFavouritesShim; copied from it without its Cilbox permission check).
    internal static class FreehandSettingFavourites
    {
        internal const int Toggle = 0, Slider = 1, Choice = 2, Button = 3;
        internal static int GetCount() => BasisSettingFavourites.Count;
        internal static int GetVersion() => BasisSettingFavourites.Version;
        internal static string GetKey(int index) => BasisSettingFavourites.TryGet(index, out BasisSettingFavourites.Entry entry) ? entry.Key : string.Empty;
        internal static string GetTitle(int index) => BasisSettingFavourites.TryGet(index, out BasisSettingFavourites.Entry entry) ? BasisSettingFavourites.DisplayTitle(entry) : string.Empty;
        internal static int GetKind(int index) => BasisSettingFavourites.TryGet(index, out BasisSettingFavourites.Entry entry) ? (int)entry.Kind : -1;

        internal static bool IsOn(int index) => BasisSettingFavourites.TryGet(index, out BasisSettingFavourites.Entry entry) && BasisSettingFavourites.TryGetValue(entry.Key, out bool on) && on;
        internal static bool SetOn(int index, bool on) => BasisSettingFavourites.TryGet(index, out BasisSettingFavourites.Entry entry) && BasisSettingFavourites.SetValue(entry.Key, on);
        internal static bool Remove(int index) => BasisSettingFavourites.TryGet(index, out BasisSettingFavourites.Entry entry) && BasisSettingFavourites.Remove(entry.Key);   // takes it out of the favourites
        internal static bool Press(int index) => BasisSettingFavourites.TryGet(index, out BasisSettingFavourites.Entry entry) && BasisSettingFavourites.Press(entry.Key);

        internal static float GetMin(int index) => BasisSettingFavourites.TryGet(index, out BasisSettingFavourites.Entry entry) ? entry.Slider.SliderMin : 0f;
        internal static float GetMax(int index) => BasisSettingFavourites.TryGet(index, out BasisSettingFavourites.Entry entry) ? entry.Slider.SliderMax : 0f;
        internal static float GetNormalized(int index)
        {
            if (!BasisSettingFavourites.TryGet(index, out BasisSettingFavourites.Entry entry) || !BasisSettingFavourites.TryGetSlider(entry.Key, out float value)) return 0f;
            return Mathf.InverseLerp(entry.Slider.SliderMin, entry.Slider.SliderMax, value);
        }
        internal static string GetValueText(int index) => BasisSettingFavourites.TryGet(index, out BasisSettingFavourites.Entry entry) && BasisSettingFavourites.TryGetSlider(entry.Key, out float value) ? BasisSettingFavourites.FormatSlider(entry, value) : string.Empty;
        internal static string FormatValue(int index, float value) => BasisSettingFavourites.TryGet(index, out BasisSettingFavourites.Entry entry) && entry.Kind == BasisSettingFavourites.Kind.Slider ? BasisSettingFavourites.FormatSlider(entry, BasisSettingFavourites.Conform(entry, value)) : string.Empty;
        internal static bool SetNormalized(int index, float normalized) => BasisSettingFavourites.TryGet(index, out BasisSettingFavourites.Entry entry) && BasisSettingFavourites.SetSlider(entry.Key, Mathf.Lerp(entry.Slider.SliderMin, entry.Slider.SliderMax, Mathf.Clamp01(normalized)));

        internal static int GetOptionCount(int index) => BasisSettingFavourites.TryGet(index, out BasisSettingFavourites.Entry entry) ? entry.OptionCount : 0;
        internal static string GetOptionLabel(int index, int option) => BasisSettingFavourites.TryGet(index, out BasisSettingFavourites.Entry entry) ? BasisSettingFavourites.OptionLabel(entry, option) : string.Empty;
        internal static int GetSelected(int index) => BasisSettingFavourites.TryGet(index, out BasisSettingFavourites.Entry entry) && BasisSettingFavourites.TryGetChoice(entry.Key, out int option) ? option : -1;
        internal static bool Select(int index, int option) => BasisSettingFavourites.TryGet(index, out BasisSettingFavourites.Entry entry) && BasisSettingFavourites.SetChoice(entry.Key, option);
    }
}
