using Basis.BasisUI;
using Basis.Scripts.UI.UI_Panels;
using UnityEngine;
using UnityEngine.UI;

// Temporary capture helper for the settings UI pass. Delete when done.
public static class ZzSettingsShot
{
    public static string Tab = "settings.tab.general";
    public static float Scroll = 1f;

    public static void OpenTab()
    {
        SettingsProvider.OpenToTab(Tab);
    }

    public static void ExpandAll()
    {
        for (int pass = 0; pass < 6; pass++)
        {
            bool any = false;
            foreach (PanelSectionToggle s in Object.FindObjectsByType<PanelSectionToggle>(FindObjectsInactive.Exclude))
            {
                if (!s.Expanded)
                {
                    s.SetExpanded(true);
                    any = true;
                }
            }
            if (!any)
            {
                break;
            }
        }
    }

    public static void ScrollTo()
    {
        foreach (ScrollRect r in Object.FindObjectsByType<ScrollRect>(FindObjectsInactive.Exclude))
        {
            if (r.vertical && r.content != null && r.content.rect.height > r.viewport.rect.height + 1f)
            {
                r.verticalNormalizedPosition = Scroll;
            }
        }
    }
    public static string Only = "Networking";

    public static void ExpandOnly()
    {
        foreach (PanelSectionToggle s in Object.FindObjectsByType<PanelSectionToggle>(FindObjectsInactive.Exclude))
        {
            if (!s.Expanded && s.Descriptor != null && s.Descriptor.Title == Only)
            {
                s.SetExpanded(true);
            }
        }
    }

    public static void LibraryState()
    {
        var sb = new System.Text.StringBuilder();
        foreach (var key in BasisDataStoreItemKeys.DisplayKeys())
        {
            if (key == null || !key.PinnedSettings.IsPinned)
            {
                continue;
            }
            bool cached = CachedMetaData.TryGetMeta(key.Url, out _);
            sb.Append(key.Url).Append(" embedded=").Append(key.EmbeddedSettings.IsEmbedded).Append(" src=").Append(key.EmbeddedSettings.SourceType).Append(" mode=").Append(key.Mode).Append(" cached=").Append(cached).Append(" notWorking=").Append(CachedMetaData.IsNotWorking(key.Url)).Append(" catalogHas=").Append(System.Array.Exists(EmbeddedItems.HardcodedKeys, k => k.Url == key.Url)).Append('\n');
        }
        System.IO.File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "BasisEditorCommands", "library_state.txt"), sb.ToString());
    }
}
