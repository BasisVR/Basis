using System.Collections.Generic;
using Basis.Editor.Localization;
using UnityEditor;
using UnityEngine;
using Fix = BasisContentStats.Fix;
using Platform = BasisContentStats.Platform;
using State = BasisEditorUI.State;

public sealed class BasisContentStatsWindow : EditorWindow
{
    [SerializeField] private BasisContentBase content;
    [SerializeField] private int platformIndex, tabIndex;
    [SerializeField] private bool showAllRows, showErrors = true, showWarnings = true, showInfo;
    private BasisContentStats stats;
    private Vector2 scroll;
    private const int RowCap = 150, IssueCap = 40;
    private const float LabelWidth = 150f, FixWidth = 100f;
    public static void Open(BasisContentBase target)
    {
        if (target == null)
        {
            return;
        }
        BasisContentStatsWindow window = GetWindow<BasisContentStatsWindow>();
        window.titleContent = new GUIContent(BasisEditorLocalization.Get("sdk.stats.window.title"));
        window.minSize = new Vector2(520f, 420f);
        window.content = target;
        window.platformIndex = EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android ? 1 : 0;
        window.Refresh();
        window.Show();
        window.Focus();
    }
    private void OnEnable()
    {
        titleContent = new GUIContent(BasisEditorLocalization.Get("sdk.stats.window.title"));
    }
    private void Refresh()
    {
        stats = content != null ? BasisContentStats.Collect(content) : null;
        Repaint();
    }
    private static string L(string key)
    {
        return BasisEditorLocalization.Get(key);
    }
    private static string L(string key, params object[] args)
    {
        return BasisEditorLocalization.Get(key, args);
    }
    private void OnGUI()
    {
        if (content != null && stats == null)
        {
            Refresh();
        }
        scroll = BasisEditorUI.BeginPage(scroll);
        if (content == null || stats == null)
        {
            BasisEditorUI.Header(L("sdk.stats.window.title"), L("sdk.stats.window.subtitle"));
            BasisEditorUI.Help(L("sdk.stats.noTarget"), MessageType.Info);
            BasisEditorUI.EndPage();
            return;
        }
        string kindTitle = L(stats.Kind == BasisContentStats.ContentKind.Avatar ? "sdk.stats.title.avatar" : stats.Kind == BasisContentStats.ContentKind.World ? "sdk.stats.title.world" : "sdk.stats.title.prop");
        BasisEditorUI.Header(kindTitle + "  -  " + stats.Name, L("sdk.stats.window.subtitle"));
        EditorGUILayout.BeginHorizontal();
        platformIndex = BasisEditorUI.Tabs(platformIndex, BasisContentStats.PlatformLabel(Platform.PC), BasisContentStats.PlatformLabel(Platform.Android));
        if (BasisEditorUI.SecondaryButton(L("sdk.stats.refresh"), 24f, GUILayout.Width(90f)))
        {
            Refresh();
            GUIUtility.ExitGUI();
        }
        EditorGUILayout.EndHorizontal();
        Platform platform = (Platform)platformIndex;
        DrawSummary(platform);
        DrawIssues();
        tabIndex = BasisEditorUI.Tabs(tabIndex, L("sdk.stats.tab.overview"), L("sdk.stats.tab.textures", stats.TextureList.Count), L("sdk.stats.tab.meshes", stats.MeshList.Count), L("sdk.stats.tab.materials", stats.MaterialList.Count), L("sdk.stats.tab.components"), L("sdk.stats.tab.bee"));
        switch (tabIndex)
        {
            case 0:
            {
                DrawOverview(platform);
                break;
            }
            case 1:
            {
                DrawTextures(platform);
                break;
            }
            case 2:
            {
                DrawMeshes();
                break;
            }
            case 3:
            {
                DrawMaterials(platform);
                break;
            }
            case 4:
            {
                DrawComponents();
                break;
            }
            default:
            {
                DrawBee();
                break;
            }
        }
        BasisEditorUI.Note(L("sdk.stats.footer", stats.CollectMilliseconds.ToString("0")));
        BasisEditorUI.EndPage();
    }
    private void DrawSummary(Platform platform)
    {
        using (BasisEditorUI.Card(L("sdk.stats.summary")))
        {
            for (int Index = 0; Index < 2; Index++)
            {
                Platform each = (Platform)Index;
                Verdict(each, out string verdict, out State state);
                BasisEditorUI.PillRow(BasisContentStats.PlatformLabel(each), verdict, state);
            }
            BasisEditorUI.Divider();
            BasisEditorUI.Row(L("sdk.stats.vram", BasisContentStats.PlatformLabel(platform)), BasisContentStats.FormatBytes(stats.VramFor(platform)));
            BasisEditorUI.Row(L("sdk.stats.row.triangles"), stats.Triangles.ToString("N0"));
            BasisEditorUI.Row(L("sdk.stats.row.issues"), L("sdk.stats.row.issuesValue", stats.Count(BasisContentStats.Severity.Error), stats.Count(BasisContentStats.Severity.Warning), stats.Count(BasisContentStats.Severity.Info)), stats.Count(BasisContentStats.Severity.Error) > 0 ? State.Bad : stats.Count(BasisContentStats.Severity.Warning) > 0 ? State.Warn : State.Good);
            if (stats.Kind != BasisContentStats.ContentKind.Avatar)
            {
                BasisEditorUI.Note(L(stats.Kind == BasisContentStats.ContentKind.World ? "sdk.stats.note.world" : "sdk.stats.note.prop"));
            }
        }
    }
    private void Verdict(Platform platform, out string verdict, out State state)
    {
        bool blocked = false, trimmed = false;
        for (int Index = 0; Index < stats.Metrics.Count; Index++)
        {
            BasisContentStats.Metric metric = stats.Metrics[Index];
            if (!metric.HasLimit || metric.ValueFor(platform) <= metric.LimitFor(platform) + metric.Protected)
            {
                continue;
            }
            if (metric.Hard)
            {
                blocked = true;
            }
            else
            {
                trimmed = true;
            }
        }
        if (stats.Kind == BasisContentStats.ContentKind.World)
        {
            verdict = L("sdk.stats.verdict.noLimits");
            state = State.Neutral;
        }
        else if (stats.Kind == BasisContentStats.ContentKind.Prop)
        {
            verdict = blocked || trimmed ? L("sdk.stats.verdict.overBudget") : L("sdk.stats.verdict.withinBudget");
            state = blocked || trimmed ? State.Warn : State.Good;
        }
        else if (blocked)
        {
            verdict = L("sdk.stats.verdict.blocked");
            state = State.Bad;
        }
        else if (trimmed)
        {
            verdict = L("sdk.stats.verdict.trimmed");
            state = State.Warn;
        }
        else
        {
            verdict = L("sdk.stats.verdict.loads");
            state = State.Good;
        }
    }
    private void DrawIssues()
    {
        if (stats.Issues.Count == 0)
        {
            using (BasisEditorUI.Card())
            {
                BasisEditorUI.PassFail(true, L("sdk.stats.noIssues"));
            }
            return;
        }
        DrawIssueGroup(BasisContentStats.Severity.Error, ref showErrors, "sdk.stats.issues.errors", MessageType.Error);
        DrawIssueGroup(BasisContentStats.Severity.Warning, ref showWarnings, "sdk.stats.issues.warnings", MessageType.Warning);
        DrawIssueGroup(BasisContentStats.Severity.Info, ref showInfo, "sdk.stats.issues.info", MessageType.Info);
    }
    private void DrawIssueGroup(BasisContentStats.Severity severity, ref bool expanded, string titleKey, MessageType type)
    {
        int count = stats.Count(severity);
        if (count == 0)
        {
            return;
        }
        if (BasisEditorUI.BeginFoldout(ref expanded, L(titleKey, count)))
        {
            int shown = 0;
            for (int Index = 0; Index < stats.Issues.Count; Index++)
            {
                BasisContentStats.Issue issue = stats.Issues[Index];
                if (issue.Severity != severity)
                {
                    continue;
                }
                if (!showAllRows && shown >= IssueCap)
                {
                    break;
                }
                shown++;
                EditorGUILayout.BeginHorizontal();
                BasisEditorUI.Help(issue.Message, type);
                bool fix = issue.Fix != Fix.None && issue.Fix != Fix.TextureQuality && BasisEditorUI.SecondaryButton(FixLabel(issue.Fix), 22f, GUILayout.Width(FixWidth));
                if (issue.Context != null && BasisEditorUI.SecondaryButton(L("sdk.stats.select"), 22f, GUILayout.Width(60f)))
                {
                    Ping(issue.Context);
                }
                EditorGUILayout.EndHorizontal();
                if (fix)
                {
                    Perform(issue.Fix, issue.Platform, issue.Texture, issue.Mesh);
                }
                if (issue.Fix == Fix.TextureQuality && issue.Texture != null && issue.Texture.Importer != null)
                {
                    DrawTextureQuality(issue.Texture, issue.Platform, false);
                }
            }
            if (count > shown)
            {
                DrawShowAll(count - shown);
            }
        }
        BasisEditorUI.EndFoldout();
    }
    private void DrawShowAll(int hidden)
    {
        if (BasisEditorUI.SecondaryButton(L("sdk.stats.showAll", hidden)))
        {
            showAllRows = true;
        }
    }
    private string FixLabel(Fix fix)
    {
        switch (fix)
        {
            case Fix.TextureReadable:
            {
                return L("sdk.stats.fix.readable");
            }
            case Fix.RemoveMissingScripts:
            {
                return L("sdk.stats.fix.missingScripts");
            }
            case Fix.TrimMaterialSlots:
            {
                return L("sdk.stats.fix.trimSlots");
            }
            default:
            {
                return L("sdk.stats.fix.show");
            }
        }
    }
    private void Perform(Fix fix, Platform platform, BasisContentStats.TextureInfo texture, BasisContentStats.MeshInfo mesh)
    {
        switch (fix)
        {
            case Fix.ShowTextures:
            {
                tabIndex = 1;
                platformIndex = (int)platform;
                return;
            }
            case Fix.ShowMeshes:
            {
                tabIndex = 2;
                return;
            }
            case Fix.ShowMaterials:
            {
                tabIndex = 3;
                platformIndex = (int)platform;
                return;
            }
            case Fix.TextureReadable:
            {
                BasisContentStats.DisableReadWrite(texture);
                break;
            }
            case Fix.RemoveMissingScripts:
            {
                stats.RemoveMissingScripts();
                break;
            }
            case Fix.TrimMaterialSlots:
            {
                BasisContentStats.TrimMaterialSlots(mesh);
                break;
            }
            default:
            {
                return;
            }
        }
        Refresh();
        GUIUtility.ExitGUI();
    }
    private static string Projected(long bytes)
    {
        return bytes >= 0 ? BasisContentStats.FormatBytes(bytes) : "?";
    }
    private void DrawTextureQuality(BasisContentStats.TextureInfo texture, Platform platform, bool readableButton)
    {
        int currentSize = BasisContentStats.MaxSizeFor(texture, platform);
        TextureImporterFormat currentFormat = BasisContentStats.SettingFor(texture, platform);
        int largestSource = Mathf.Max(32, Mathf.NextPowerOfTwo(Mathf.Max(texture.SourceWidth, texture.SourceHeight)));
        List<int> sizes = new List<int>();
        for (int Index = 0; Index < BasisContentStats.SizeChoices.Length; Index++)
        {
            int size = BasisContentStats.SizeChoices[Index];
            if (size <= largestSource || size == currentSize)
            {
                sizes.Add(size);
            }
        }
        if (!sizes.Contains(currentSize))
        {
            sizes.Add(currentSize);
            sizes.Sort();
        }
        GUIContent[] sizeLabels = new GUIContent[sizes.Count];
        for (int Index = 0; Index < sizes.Count; Index++)
        {
            sizeLabels[Index] = new GUIContent(L("sdk.stats.quality.option", sizes[Index], Projected(BasisContentStats.ProjectBytes(texture, platform, sizes[Index], currentFormat))));
        }
        List<TextureImporterFormat> formats = new List<TextureImporterFormat>(platform == Platform.Android ? BasisContentStats.AndroidFormatChoices : BasisContentStats.PcFormatChoices);
        if (!formats.Contains(currentFormat))
        {
            formats.Insert(1, currentFormat);
        }
        GUIContent[] formatLabels = new GUIContent[formats.Count];
        for (int Index = 0; Index < formats.Count; Index++)
        {
            string bytes = Projected(BasisContentStats.ProjectBytes(texture, platform, currentSize, formats[Index]));
            formatLabels[Index] = new GUIContent(formats[Index] == TextureImporterFormat.Automatic ? L("sdk.stats.quality.automatic", BasisContentStats.AutomaticFor(texture, platform), bytes) : L("sdk.stats.quality.option", formats[Index], bytes));
        }
        string platformLabel = BasisContentStats.PlatformLabel(platform);
        EditorGUILayout.BeginHorizontal();
        GUILayout.Space(12f);
        EditorGUILayout.LabelField(new GUIContent(L("sdk.stats.quality.label", platformLabel), L("sdk.stats.quality.tooltip", platformLabel)), EditorStyles.miniLabel, GUILayout.Width(90f));
        int sizeIndex = EditorGUILayout.Popup(sizes.IndexOf(currentSize), sizeLabels, GUILayout.Width(130f));
        int formatIndex = EditorGUILayout.Popup(formats.IndexOf(currentFormat), formatLabels, GUILayout.Width(200f));
        GUILayout.FlexibleSpace();
        bool readable = readableButton && texture.Readable && BasisEditorUI.SecondaryButton(L("sdk.stats.fix.readable"), 20f, GUILayout.Width(FixWidth));
        EditorGUILayout.EndHorizontal();
        if (readable)
        {
            Perform(Fix.TextureReadable, platform, texture, null);
        }
        if (sizes[sizeIndex] != currentSize || formats[formatIndex] != currentFormat)
        {
            BasisContentStats.ApplyTextureQuality(texture, platform, sizes[sizeIndex], formats[formatIndex]);
            Refresh();
            GUIUtility.ExitGUI();
        }
    }
    private static void Ping(Object target)
    {
        Selection.activeObject = target;
        EditorGUIUtility.PingObject(target);
    }
    private void DrawOverview(Platform platform)
    {
        using (BasisEditorUI.Card(L(stats.Kind == BasisContentStats.ContentKind.Avatar ? "sdk.stats.card.limits" : "sdk.stats.card.budget", BasisContentStats.PlatformLabel(platform))))
        {
            for (int Index = 0; Index < stats.Metrics.Count; Index++)
            {
                BasisContentStats.Metric metric = stats.Metrics[Index];
                double value = metric.ValueFor(platform);
                if (!metric.HasLimit)
                {
                    BasisEditorUI.Row(metric.Label, BasisContentStats.FormatValue(metric, value));
                    continue;
                }
                double limit = metric.LimitFor(platform) + metric.Protected;
                float fill = limit > 0 ? (float)(value / limit) : value > 0 ? 1f : 0f;
                State state = BasisContentStats.StateFor(metric, platform);
                string text = BasisContentStats.FormatValue(metric, value) + " / " + BasisContentStats.FormatValue(metric, limit);
                EditorGUILayout.BeginHorizontal();
                BasisEditorUI.Bar(metric.Label, fill, null, state == State.Good ? BasisEditorUI.Good : BasisEditorUI.ColorFor(state), LabelWidth);
                EditorGUILayout.LabelField(text, EditorStyles.miniLabel, GUILayout.Width(150f));
                BasisEditorUI.Pill(L(metric.Hard ? "sdk.stats.pill.blocks" : "sdk.stats.pill.trims"), state);
                bool show = metric.Fix != Fix.None && state != State.Good && BasisEditorUI.SecondaryButton(FixLabel(metric.Fix), 20f, GUILayout.Width(60f));
                EditorGUILayout.EndHorizontal();
                if (show)
                {
                    Perform(metric.Fix, platform, null, null);
                }
            }
            BasisEditorUI.Note(L(stats.Kind == BasisContentStats.ContentKind.Avatar ? "sdk.stats.note.limits" : "sdk.stats.note.budget"));
        }
        using (BasisEditorUI.Card(L("sdk.stats.card.memory")))
        {
            BasisEditorUI.Row(L("sdk.stats.row.textureMemory", BasisContentStats.PlatformLabel(Platform.PC)), BasisContentStats.FormatBytes(stats.PcTextureBytes));
            BasisEditorUI.Row(L("sdk.stats.row.textureMemory", BasisContentStats.PlatformLabel(Platform.Android)), BasisContentStats.FormatBytes(stats.AndroidTextureBytes));
            BasisEditorUI.Row(L("sdk.stats.row.meshMemory"), BasisContentStats.FormatBytes(stats.MeshBytes));
            BasisEditorUI.Row(L("sdk.stats.vram", BasisContentStats.PlatformLabel(platform)), BasisContentStats.FormatBytes(stats.VramFor(platform)), BasisEditorUI.Accent);
            BasisEditorUI.Note(L("sdk.stats.note.memory"));
        }
        using (BasisEditorUI.Card(L("sdk.stats.card.geometry")))
        {
            BasisEditorUI.Row(L("sdk.stats.row.triangles"), stats.Triangles.ToString("N0"));
            BasisEditorUI.Row(L("sdk.stats.row.activeTriangles"), stats.ActiveTriangles.ToString("N0"));
            BasisEditorUI.Row(L("sdk.stats.row.vertices"), stats.Vertices.ToString("N0"));
            BasisEditorUI.Row(L("sdk.stats.metric.skinnedMeshes"), stats.SkinnedMeshes.ToString("N0"));
            BasisEditorUI.Row(L("sdk.stats.metric.basicMeshes"), stats.BasicMeshes.ToString("N0"));
            BasisEditorUI.Row(L("sdk.stats.metric.bones"), stats.Bones.ToString("N0"));
            BasisEditorUI.Row(L("sdk.stats.row.blendShapes"), stats.BlendShapes.ToString("N0"));
            BasisEditorUI.Row(L("sdk.stats.metric.bounds"), stats.BoundsSize.ToString("0.00") + " m");
        }
        using (BasisEditorUI.Card(L("sdk.stats.card.rendering")))
        {
            BasisEditorUI.Row(L("sdk.stats.row.materialSlots"), stats.MaterialSlots.ToString("N0"));
            BasisEditorUI.Row(L("sdk.stats.metric.materials"), stats.UniqueMaterials.ToString("N0"));
            BasisEditorUI.Row(L("sdk.stats.row.shaders"), stats.UniqueShaders.ToString("N0"));
            BasisEditorUI.Row(L("sdk.stats.row.textures"), stats.TextureList.Count.ToString("N0"));
            BasisEditorUI.Row(L("sdk.stats.row.lights"), L("sdk.stats.row.lightsValue", stats.Lights, stats.RealtimeLights, stats.ShadowLights));
            BasisEditorUI.Row(L("sdk.stats.row.particles"), L("sdk.stats.row.particlesValue", stats.ParticleSystems, stats.MaxParticles.ToString("N0")));
            BasisEditorUI.Row(L("sdk.stats.metric.trailRenderers"), stats.TrailRenderers.ToString("N0"));
            BasisEditorUI.Row(L("sdk.stats.metric.lineRenderers"), stats.LineRenderers.ToString("N0"));
            BasisEditorUI.Row(L("sdk.stats.row.reflectionProbes"), stats.ReflectionProbes.ToString("N0"));
            BasisEditorUI.Row(L("sdk.stats.row.cameras"), stats.Cameras.ToString("N0"), stats.Cameras > 0 && stats.Kind != BasisContentStats.ContentKind.World ? State.Warn : State.Neutral);
        }
        using (BasisEditorUI.Card(L("sdk.stats.card.physics")))
        {
            BasisEditorUI.Row(L("sdk.stats.metric.animators"), stats.Animators.ToString("N0"));
            BasisEditorUI.Row(L("sdk.stats.metric.colliders"), stats.Colliders.ToString("N0"));
            BasisEditorUI.Row(L("sdk.stats.row.rigidbodies"), stats.Rigidbodies.ToString("N0"));
            BasisEditorUI.Row(L("sdk.stats.metric.cloth"), stats.Cloth.ToString("N0"));
            BasisEditorUI.Row(L("sdk.stats.metric.jiggleRigs"), stats.JiggleRigs.ToString("N0"));
            BasisEditorUI.Row(L("sdk.stats.metric.jiggleColliders"), stats.JiggleColliders.ToString("N0"));
            BasisEditorUI.Row(L("sdk.stats.metric.cilbox"), stats.CilboxScripts.ToString("N0"));
            BasisEditorUI.Row(L("sdk.stats.row.audioSources"), stats.AudioSources.ToString("N0"));
            BasisEditorUI.Row(L("sdk.stats.row.gameObjects"), stats.GameObjects.ToString("N0"));
            BasisEditorUI.Row(L("sdk.stats.row.editorOnly"), stats.EditorOnlyObjects.ToString("N0"));
            BasisEditorUI.Row(L("sdk.stats.row.missingScripts"), stats.MissingScripts.ToString("N0"), stats.MissingScripts > 0 ? State.Bad : State.Good);
            BasisEditorUI.Row(L("sdk.stats.row.policeRemoved"), stats.PoliceRemoved.ToString("N0"), stats.PoliceRemoved > 0 ? State.Bad : State.Good);
            BasisEditorUI.Row(L("sdk.stats.row.policeConverted"), stats.PoliceConverted.ToString("N0"));
        }
    }
    private bool RowLimit(int index, int total)
    {
        if (showAllRows || index < RowCap)
        {
            return true;
        }
        DrawShowAll(total - index);
        return false;
    }
    private void DrawTextures(Platform platform)
    {
        using (BasisEditorUI.Card(L("sdk.stats.card.textures", BasisContentStats.PlatformLabel(platform), BasisContentStats.FormatBytes(stats.TextureBytesFor(platform)))))
        {
            if (stats.TextureList.Count == 0)
            {
                BasisEditorUI.Note(L("sdk.stats.empty"));
                return;
            }
            List<BasisContentStats.TextureInfo> sorted = new List<BasisContentStats.TextureInfo>(stats.TextureList);
            sorted.Sort((a, b) => b.BytesFor(platform).CompareTo(a.BytesFor(platform)));
            long largest = System.Math.Max(1, sorted[0].BytesFor(platform));
            for (int Index = 0; Index < sorted.Count; Index++)
            {
                if (!RowLimit(Index, sorted.Count))
                {
                    break;
                }
                BasisContentStats.TextureInfo texture = sorted[Index];
                bool android = platform == Platform.Android;
                int width = android ? texture.AndroidWidth : texture.PcWidth, height = android ? texture.AndroidHeight : texture.PcHeight;
                string format = android ? texture.AndroidFormat : texture.PcFormat;
                long bytes = texture.BytesFor(platform);
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.ObjectField(texture.Texture, typeof(Texture), false, GUILayout.Width(210f));
                EditorGUILayout.LabelField(new GUIContent(width + "x" + height + "  " + format + (texture.Readable ? "  R/W" : string.Empty), L("sdk.stats.tooltip.texture", texture.Shape, texture.Mips, texture.MaterialUses)), EditorStyles.miniLabel, GUILayout.Width(190f));
                BasisEditorUI.Bar(null, bytes / (float)largest, BasisContentStats.FormatBytes(bytes), BasisEditorUI.ColorFor(bytes >= BasisContentStats.TextureBadBytes ? State.Bad : bytes >= BasisContentStats.TextureWarnBytes ? State.Warn : State.Good));
                EditorGUILayout.EndHorizontal();
                if (texture.Importer != null)
                {
                    DrawTextureQuality(texture, platform, true);
                }
            }
            BasisEditorUI.Note(L("sdk.stats.note.textures"));
        }
    }
    private void DrawMeshes()
    {
        using (BasisEditorUI.Card(L("sdk.stats.card.meshes", stats.Triangles.ToString("N0"), BasisContentStats.FormatBytes(stats.MeshBytes))))
        {
            if (stats.MeshList.Count == 0)
            {
                BasisEditorUI.Note(L("sdk.stats.empty"));
                return;
            }
            long largest = 1;
            for (int Index = 0; Index < stats.MeshList.Count; Index++)
            {
                largest = System.Math.Max(largest, stats.MeshList[Index].Triangles);
            }
            for (int Index = 0; Index < stats.MeshList.Count; Index++)
            {
                if (!RowLimit(Index, stats.MeshList.Count))
                {
                    break;
                }
                BasisContentStats.MeshInfo mesh = stats.MeshList[Index];
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.ObjectField(mesh.Renderer != null ? (Object)mesh.Renderer : mesh.Mesh, typeof(Object), true, GUILayout.Width(210f));
                string detail = L(mesh.Skinned ? "sdk.stats.mesh.skinned" : "sdk.stats.mesh.basic", mesh.Vertices.ToString("N0"), mesh.SubMeshes, mesh.MaterialSlots, mesh.BlendShapes, mesh.Bones);
                EditorGUILayout.LabelField(new GUIContent(detail, BasisContentStats.FormatBytes(mesh.Bytes)), EditorStyles.miniLabel, GUILayout.Width(190f));
                BasisEditorUI.Bar(null, mesh.Triangles / (float)largest, mesh.Triangles.ToString("N0"), mesh.Active ? BasisEditorUI.Accent : BasisEditorUI.Muted);
                EditorGUILayout.EndHorizontal();
            }
            BasisEditorUI.Note(L("sdk.stats.note.meshes"));
        }
    }
    private void DrawMaterials(Platform platform)
    {
        using (BasisEditorUI.Card(L("sdk.stats.card.materials", stats.UniqueMaterials, stats.UniqueShaders)))
        {
            if (stats.MaterialList.Count == 0)
            {
                BasisEditorUI.Note(L("sdk.stats.empty"));
                return;
            }
            List<BasisContentStats.MaterialInfo> sorted = new List<BasisContentStats.MaterialInfo>(stats.MaterialList);
            sorted.Sort((a, b) => b.TextureBytesFor(platform).CompareTo(a.TextureBytesFor(platform)));
            long largest = System.Math.Max(1, sorted[0].TextureBytesFor(platform));
            for (int Index = 0; Index < sorted.Count; Index++)
            {
                if (!RowLimit(Index, sorted.Count))
                {
                    break;
                }
                BasisContentStats.MaterialInfo material = sorted[Index];
                long bytes = material.TextureBytesFor(platform);
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.ObjectField(material.Material, typeof(Material), false, GUILayout.Width(210f));
                EditorGUILayout.LabelField(new GUIContent(material.Shader, L("sdk.stats.tooltip.material", material.Uses, material.Textures)), EditorStyles.miniLabel, GUILayout.Width(190f));
                BasisEditorUI.Bar(null, bytes / (float)largest, BasisContentStats.FormatBytes(bytes));
                EditorGUILayout.EndHorizontal();
            }
            BasisEditorUI.Note(L("sdk.stats.note.materials"));
        }
    }
    private void DrawComponents()
    {
        using (BasisEditorUI.Card(L("sdk.stats.card.components", stats.ComponentCounts.Count)))
        {
            for (int Index = 0; Index < stats.ComponentCounts.Count; Index++)
            {
                BasisEditorUI.Row(stats.ComponentCounts[Index].Key, stats.ComponentCounts[Index].Value.ToString("N0"));
            }
        }
    }
    private void DrawBee()
    {
        using (BasisEditorUI.Card(L("sdk.stats.card.bee")))
        {
            BasisEditorUI.Row(L("sdk.stats.bee.contentKind"), L(stats.Kind == BasisContentStats.ContentKind.Avatar ? "sdk.stats.kind.avatar" : stats.Kind == BasisContentStats.ContentKind.World ? "sdk.stats.kind.world" : "sdk.stats.kind.prop"));
            BasisEditorUI.Row(L("sdk.stats.row.triangles"), stats.Triangles.ToString("N0"));
            BasisEditorUI.Row(L("sdk.stats.metric.materials"), stats.UniqueMaterials.ToString("N0"));
            BasisEditorUI.Row(L("sdk.stats.metric.bones"), stats.Bones.ToString("N0"));
            BasisEditorUI.Row(L("sdk.stats.bee.textureMemory", EditorUserBuildSettings.activeBuildTarget), stats.Kind == BasisContentStats.ContentKind.World ? L("sdk.stats.bee.notRecorded") : BasisContentStats.FormatBytes(stats.BeeTextureBytes));
            BasisEditorUI.Row(L("sdk.stats.bee.graphicsPipeline"), stats.GraphicsPipeline);
            BasisEditorUI.Row(L("sdk.stats.bee.boundsSize"), (stats.BoundsExtents * 2f).ToString("0.00"));
            BasisEditorUI.Note(L("sdk.stats.note.bee"));
        }
    }
}
