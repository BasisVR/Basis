using Unity.Scripting.LifecycleManagement;
using Basis.BasisUI;
using Basis.Scripts.UI.NamePlate;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TextCore.LowLevel;

/// <summary>
/// Sets the writing of a share card. All of it goes into one mesh, in which every letter knows its
/// middle and its place in the line, so the shader can pop the letters in one after the other.
/// </summary>
[AutoStaticsCleanup]
public static partial class BasisShareCardWriting
{
    public struct Line
    {
        public string Text;
        /// <summary>Middle of the line's box, seen from the side it is on.</summary>
        public Vector2 At, Box;
        public float Size, Smallest;
        public Color Color;
        public TextAlignmentOptions Align;
        public bool Wraps, Behind;
    }

    public const float Front = 0.0066f;
    private const int LongestFit = 900;
    private static readonly int spreadId = Shader.PropertyToID("_GradientScale");
    private static readonly Dictionary<Texture, Material> materials = new();
    private static readonly List<Vector3> points = new();
    private static readonly List<Vector2> uvs = new();
    private static readonly List<Vector4> letters = new();
    private static readonly List<Color32> colors = new();
    private static readonly List<(Texture Atlas, Material Material, List<int> Corners)> parts = new();
    private static TMP_FontAsset font;
    private static TextMeshPro pen;

    private static TextMeshPro Pen(Font source)
    {
        if (font == null)
        {
            TMP_FontAsset names = BasisRemoteNamePlateDriver.NameFont;
            font = TMP_FontAsset.CreateFontAsset(source, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024);
            font.name = "Share Card Font";
            if (names != null) font.fallbackFontAssetTable = new List<TMP_FontAsset> { names };
        }
        if (pen == null)
        {
            GameObject holder = new GameObject("Share Card Pen") { hideFlags = HideFlags.HideAndDontSave };
            pen = holder.AddComponent<TextMeshPro>();
            pen.richText = false;
        }
        pen.gameObject.SetActive(true);
        return pen;
    }

    private static void Set(in Line line)
    {
        string text = BasisContentShareText.Verbatim(line.Text);
        TMP_FontAsset fitting = BasisTMPFontFallbacks.FontForText(font, text);
        if (pen.font != fitting) pen.font = fitting;
        pen.rectTransform.sizeDelta = line.Box;
        pen.alignment = line.Align;
        pen.color = line.Color;
        pen.fontSize = line.Size;
        pen.enableAutoSizing = line.Smallest > 0f && line.Smallest < line.Size;
        pen.fontSizeMin = line.Smallest;
        pen.fontSizeMax = line.Size;
        pen.textWrappingMode = line.Wraps ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
        pen.overflowMode = TextOverflowModes.Ellipsis;
        pen.text = text;
    }

    public static void Write(List<Line> lines, Font source, Material letter, Mesh mesh, MeshRenderer renderer)
    {
        points.Clear(); uvs.Clear(); letters.Clear(); colors.Clear(); parts.Clear();
        Pen(source);
        try
        {
            foreach (Line line in lines)
            {
                if (string.IsNullOrEmpty(line.Text)) continue;
                Set(line);
                pen.ForceMeshUpdate(true, true);
                Take(line, letter);
            }
        }
        finally { pen.gameObject.SetActive(false); }

        mesh.Clear();
        mesh.indexFormat = points.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        mesh.SetVertices(points);
        mesh.SetUVs(0, uvs);
        mesh.SetUVs(2, letters);
        mesh.SetColors(colors);
        mesh.subMeshCount = parts.Count;
        Material[] used = new Material[parts.Count];
        for (int i = 0; i < parts.Count; i++)
        {
            mesh.SetTriangles(parts[i].Corners, i, false);
            used[i] = parts[i].Material;
        }
        mesh.bounds = new Bounds(Vector3.zero, new Vector3(0.6f, 0.75f, 0.05f));
        renderer.sharedMaterials = used;
    }

    private static void Take(in Line line, Material letter)
    {
        TMP_TextInfo info = pen.textInfo;
        for (int c = 0; c < info.characterCount; c++)
        {
            TMP_CharacterInfo character = info.characterInfo[c];
            if (!character.isVisible || character.elementType != TMP_TextElementType.Character) continue;
            TMP_MeshInfo from = info.meshInfo[character.materialReferenceIndex];
            List<int> corners = CornersFor(from.material, letter);
            if (corners == null) continue;
            int first = character.vertexIndex, to = points.Count;
            Vector3 middle = Placed((from.vertices[first] + from.vertices[first + 2]) * 0.5f, line);
            for (int k = 0; k < 4; k++)
            {
                points.Add(Placed(from.vertices[first + k], line));
                uvs.Add(from.uvs0[first + k]);
                letters.Add(new Vector4(middle.x, middle.y, middle.z, c / (float)info.characterCount));
                colors.Add(from.colors32[first + k]);
            }
            corners.Add(to); corners.Add(to + 1); corners.Add(to + 2);
            corners.Add(to + 2); corners.Add(to + 3); corners.Add(to);
        }
    }

    private static Vector3 Placed(Vector3 p, in Line line)
    {
        float x = p.x + line.At.x, y = p.y + line.At.y;
        return line.Behind ? new Vector3(-x, y, Front) : new Vector3(x, y, -Front);
    }

    private static List<int> CornersFor(Material source, Material letter)
    {
        Texture atlas = source != null ? source.mainTexture : null;
        if (atlas == null || !source.HasProperty(spreadId)) return null;
        foreach ((Texture Atlas, Material Material, List<int> Corners) part in parts) if (part.Atlas == atlas) return part.Corners;
        if (!materials.TryGetValue(atlas, out Material material) || material == null)
        {
            material = new Material(letter) { name = letter.name + " (" + atlas.name + ")", mainTexture = atlas };
            material.SetFloat(spreadId, source.GetFloat(spreadId));
            materials[atlas] = material;
        }
        List<int> corners = new List<int>();
        parts.Add((atlas, material, corners));
        return corners;
    }

    /// <summary>The biggest letters that fit the box. When even the smallest do not, as many whole words as there is room for.</summary>
    public static (string Text, float Size, bool Cut) Fit(string message, Vector2 box, float biggest, float smallest, Color color, Font source)
    {
        Pen(source);
        try
        {
            string shown = message.Length > LongestFit ? message.Substring(0, LongestFit) : message;
            Set(new Line { Text = shown, Box = box, Size = biggest, Color = color, Align = TextAlignmentOptions.TopLeft, Wraps = true });
            float Tall(string text) => pen.GetPreferredValues(BasisContentShareText.Verbatim(text), box.x, 100f).y;
            if (shown.Length == message.Length)
            {
                for (float size = biggest; size > smallest - 0.001f; size -= 0.03f)
                {
                    pen.fontSize = size;
                    if (Tall(message) <= box.y) return (message, size, false);
                }
            }
            pen.fontSize = smallest;
            int low = 0, high = shown.Length;
            while (low < high)
            {
                int middle = (low + high + 1) / 2;
                if (Tall(shown.Substring(0, middle) + "...") <= box.y) low = middle; else high = middle - 1;
            }
            int word = shown.LastIndexOf(' ', Mathf.Max(low - 1, 0));
            int end = word > low / 2 ? word : low;
            if (end > 0 && char.IsHighSurrogate(shown[end - 1])) end--;
            return (shown.Substring(0, end).TrimEnd(' ', ',', '.', '\n') + "...", smallest, true);
        }
        finally { pen.gameObject.SetActive(false); }
    }
}
