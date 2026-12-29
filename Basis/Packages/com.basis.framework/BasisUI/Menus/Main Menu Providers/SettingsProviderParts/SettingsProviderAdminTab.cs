using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Basis.BasisUI
{
    /// <summary>
    /// Admin tab: the server's own configuration, which it keeps on disk. The rows are made by <see cref="AdminPage"/>.
    /// Acting on players lives in <see cref="PlayerModerationTools"/>.
    /// </summary>
    [AutoStaticsCleanup]
    public static partial class SettingsProviderAdminTab
    {
        /// <summary>The player a moderator last opened in the Players window. Whatever picks a person on this tab starts with it.</summary>
        public static string SelectedPlayerUuid;

        /// <summary>Lets a package add its own switch among the locks. Each is handed the place its rows go.</summary>
        public static readonly List<Action<RectTransform>> LockSectionBuilders = new();

        public static PanelTabPage AdminTab(PanelTabGroup tabGroup)
        {
            PanelTabPage tab = PanelTabPage.CreateVertical(tabGroup.Descriptor.ContentParent);
            Basis.Scripts.UI.BasisExactClick.Mark(tab);
            tab.Descriptor.SetIcon(AddressableAssets.Sprites.Settings);
            tab.Descriptor.SetTitle(BasisLocalization.Get("settings.tab.admin"));
            tab.gameObject.AddComponent<AdminPage>().Build(tab);
            tab.Descriptor.ForceRebuild();
            return tab;
        }
    }
}
