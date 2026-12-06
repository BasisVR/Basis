// Direct use of the Vixxy menu items of the local avatar (replaces BasisVixxyShim; copied from it, it never needed Cilbox).
using System.Collections.Generic;
using Basis.Scripts.BasisSdk;
using Basis.Scripts.BasisSdk.Players;
using HVR.Vixxy;
using UnityEngine;

namespace HVR.Freehand.Internal
{
    /// <summary>
    /// The HVR Vixxy menu items of the local avatar, as the Avatar page reads them: finds the items and
    /// flattens what the menu needs (titles, values, choices) to primitives. Writes go
    /// through HVRVixxyMenuItem.ApplyValue.
    ///
    /// Vixxy menu items are wearer-only by design: on a remote avatar the control is never resolved and
    /// the value is meaningless, so only the local avatar's items are read; <see cref="HasControl"/> is
    /// the cheap readiness check.
    /// </summary>
    internal static class FreehandVixxy
    {
        // Tests only: the items to read instead of the local avatar's (HVRVixxyMenuItem and HVRFreehandMenuItem components).
        internal static List<MonoBehaviour> Fake;

        // Seconds between two walks through the same avatar looking for items (an item added to it meanwhile shows up after at most this long).
        private const float RescanSeconds = 2f;
        private static readonly List<MonoBehaviour> s_found = new List<MonoBehaviour>();
        private static readonly List<MonoBehaviour> s_walk = new List<MonoBehaviour>();
        private static BasisAvatar s_scanned;
        private static float s_scanAgainAt;

        // The menu items of the local avatar, into a list the caller keeps (no new array each time): its HVR Vixxy Menu Items and HVR Freehand Menu Items, in hierarchy order.
        internal static void GetLocalMenuItems(List<MonoBehaviour> into)
        {
            into.Clear();
            if (Fake != null)
            {
                into.AddRange(Fake);
                return;
            }
            BasisLocalPlayer player = BasisLocalPlayer.Instance;
            BasisAvatar avatar = player != null ? player.BasisAvatar : null;
            if (avatar == null)
            {
                s_scanned = null;
                s_found.Clear();
                return;
            }
            if (avatar != s_scanned || Time.unscaledTime >= s_scanAgainAt)
            {
                s_scanned = avatar;
                s_scanAgainAt = Time.unscaledTime + RescanSeconds;
                avatar.GetComponentsInChildren(true, s_walk);
                s_found.Clear();
                for (int i = 0, iEnd = s_walk.Count; i < iEnd; i++)
                {
                    if (s_walk[i] is HVRVixxyMenuItem || s_walk[i] is HVR.Freehand.HVRFreehandMenuItem) s_found.Add(s_walk[i]);
                }
                s_walk.Clear();   // (no reference kept to the avatar's other components)
            }
            for (int i = 0, iEnd = s_found.Count; i < iEnd; i++)
            {
                if (s_found[i] != null) into.Add(s_found[i]);   // (not one that was destroyed since the walk)
            }
        }

        internal static bool HasControl(HVRVixxyMenuItem item)
        {
            return item != null && item.Control != null;
        }

        // A menu item with no control attached is a folder: it shows the menu items below it in the hierarchy. (The item resolves its control only once the avatar is ready, so a
        // control component on the same object counts before that.)
        internal static bool IsFolder(HVRVixxyMenuItem item)
        {
            return item != null && item.Control == null && !item.TryGetComponent(out HVRVixxyControl _);
        }

        internal static float DefaultValue(HVRVixxyMenuItem item)
        {
            return HasControl(item) ? item.Control.defaultValue : 0f;
        }

        internal static float MinValue(HVRVixxyMenuItem item)
        {
            return AllChoicesValid(item) ? item.Control.Min() : 0f;
        }

        internal static float MaxValue(HVRVixxyMenuItem item)
        {
            return AllChoicesValid(item) ? item.Control.Max() : 0f;
        }

        internal static int ChoiceCount(HVRVixxyMenuItem item)
        {
            if (HasControl(item) == false || item.Control.choices == null)
            {
                return 0;
            }

            return item.Control.choices.Length;
        }

        internal static float ChoiceValue(HVRVixxyMenuItem item, int index)
        {
            return IsValidChoice(item, index) ? item.Control.choices[index].value : 0f;
        }

        internal static string ChoiceTitle(HVRVixxyMenuItem item, int index)
        {
            return IsValidChoice(item, index) ? item.Control.choices[index].title : string.Empty;
        }

        internal static bool IsSlider(HVRVixxyMenuItem item)
        {
            return item != null && item.Presentation == HVRVixxyControlPresentation.Slider;
        }

        internal static string Title(HVRVixxyMenuItem item)
        {
            return item != null ? item.ResolveTitle() ?? string.Empty : string.Empty;
        }

        private static bool IsValidChoice(HVRVixxyMenuItem item, int index)
        {
            return index >= 0 && index < ChoiceCount(item) && item.Control.choices[index] != null;
        }

        // Min()/Max()/IsRegularToggle dereference choice entries, so a half-authored control would throw
        // an NRE into the menu. Verify before handing them the array.
        private static bool AllChoicesValid(HVRVixxyMenuItem item)
        {
            int count = ChoiceCount(item);
            if (count == 0)
            {
                return false;
            }

            HVRVixxyChoiceControl[] choices = item.Control.choices;
            for (int i = 0; i < count; i++)
            {
                if (choices[i] == null)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
