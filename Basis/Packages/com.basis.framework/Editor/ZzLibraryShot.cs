using Basis.BasisUI;
using UnityEngine;

public static class ZzLibraryShot
{
    public static string Match = "";

    public static void Open()
    {
        BasisMainMenu.Open();
    }

    public static void Run()
    {
        var provider = BasisMainMenu.FindProvider(Match);
        if (provider == null) { Debug.Log("[ZzLibraryShot] no provider " + Match); return; }
        provider.RunAction();
        Debug.Log("[ZzLibraryShot] ran " + Match);
    }

    public static void Titles()
    {
        foreach (var p in BasisMainMenu.Providers) Debug.Log("[ZzLibraryShot] provider '" + p?.Title + "' order " + p?.Order + " hidden " + p?.Hidden);
    }

    public static void Dump()
    {
        var sb = new System.Text.StringBuilder();
        foreach (Canvas c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude))
        {
            if (!c.isRootCanvas) continue;
            sb.Append("#### CANVAS ").Append(c.name).Append('\n');
            RectTransform root = (RectTransform)c.transform;
            Walk(root, root, 0, sb);
        }
        System.IO.File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "BasisEditorCommands", "dump_" + Match.Replace(' ', '_') + ".txt"), sb.ToString());
        Debug.Log("[ZzLibraryShot] dumped");
    }

    private static void Walk(RectTransform t, RectTransform root, int depth, System.Text.StringBuilder sb)
    {
        if (!t.gameObject.activeInHierarchy) return;
        Vector3[] c = new Vector3[4];
        t.GetWorldCorners(c);
        Vector3 a = root.InverseTransformPoint(c[0]), b = root.InverseTransformPoint(c[2]);
        Rect r = root.rect;
        float x0 = a.x - r.xMin, y0 = r.yMax - b.y, w = b.x - a.x, h = b.y - a.y;
        sb.Append(' ', depth * 2).Append(t.name).Append($"  [{x0:F0},{y0:F0} {w:F0}x{h:F0}]");
        foreach (Component comp in t.GetComponents<Component>())
        {
            if (comp == null) continue;
            System.Type ty = comp.GetType();
            object P(string n) { var pi = ty.GetProperty(n); return pi != null ? pi.GetValue(comp) : null; }
            if (comp is Behaviour be && !be.enabled) continue;
            string tn = ty.Name;
            if (ty.FullName == "UnityEngine.UI.Image" || tn == "BasisImageBackground")
            {
                Sprite sp = P("sprite") as Sprite;
                Material mat = P("material") as Material;
                sb.Append($" IMG[{tn}]({(sp ? sp.name : "-")} #{ColorUtility.ToHtmlStringRGBA((Color)P("color"))} ppu{P("pixelsPerUnitMultiplier")} {P("type")}{(mat && mat.name != "Default UI Material" ? " mat=" + mat.name : "")})");
            }
            else if (tn == "RawImage")
            {
                Texture tex = P("texture") as Texture;
                sb.Append($" RAW({(tex ? tex.name : "-")} #{ColorUtility.ToHtmlStringRGBA((Color)P("color"))})");
            }
            else if (tn.StartsWith("TextMeshPro"))
            {
                string text = (string)P("text") ?? "";
                sb.Append($" TXT(\"{text.Replace("\n", "\\n")}\" {P("fontSize")} {P("fontStyle")} #{ColorUtility.ToHtmlStringRGBA((Color)P("color"))} {P("alignment")})");
            }
            else if (tn == "Mask") sb.Append(" MASK");
            else if (comp is CanvasGroup g) sb.Append($" CG({g.alpha:F2})");
            else if (tn.Contains("LayoutGroup")) sb.Append($" {tn}(pad{P("padding")} sp{P("spacing")} {P("childAlignment")})");
            else if (tn is "Button" or "Toggle" or "TMP_Dropdown" or "TMP_InputField" or "Scrollbar" or "ScrollRect" or "Slider") sb.Append($" SEL({tn} {P("interactable")})");
            else if (tn.StartsWith("Panel") || tn.StartsWith("UiStyle") || tn.StartsWith("Basis")) sb.Append($" <{tn}>");
        }
        sb.Append('\n');
        for (int i = 0; i < t.childCount; i++)
        {
            if (t.GetChild(i) is RectTransform child) Walk(child, root, depth + 1, sb);
        }
    }
}
