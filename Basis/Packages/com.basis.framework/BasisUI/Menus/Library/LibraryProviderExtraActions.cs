using Unity.Scripting.LifecycleManagement;
using System;
using System.Collections.Generic;
using Basis.Scripts.UI.UI_Panels;
using UnityEngine;

namespace Basis.BasisUI
{
    public partial class LibraryProvider
    {
        [NoAutoStaticsCleanup] private static readonly List<(string LabelKey, Action Action)> extraActions = new List<(string LabelKey, Action Action)>();
        public static void RegisterExtraAction(string labelKey, Action action)
        {
            if (string.IsNullOrEmpty(labelKey) || action == null)
            {
                return;
            }
            for (int Index = 0; Index < extraActions.Count; Index++)
            {
                if (extraActions[Index].LabelKey == labelKey)
                {
                    extraActions[Index] = (labelKey, action);
                    return;
                }
            }
            extraActions.Add((labelKey, action));
        }
        public static void UnregisterExtraAction(string labelKey)
        {
            extraActions.RemoveAll(entry => entry.LabelKey == labelKey);
        }
        private static void AddRegisteredExtraActions(PanelTabGroup group)
        {
            for (int Index = 0; Index < extraActions.Count; Index++)
            {
                (string labelKey, Action action) = extraActions[Index];
                group.AddExtraAction(BasisLocalization.Get(labelKey), action, new Vector2(70, 80));
            }
        }
    }
}
