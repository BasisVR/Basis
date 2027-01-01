using Basis.BasisUI;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using static SerializableBasis;
using Line = BasisShareCardWriting.Line;

/// <summary>What a card shows, which is only ever what the share really holds.</summary>
public partial class BasisShareCard
{
    private const float Wide = BasisShareCardMotion.Wide, Tall = BasisShareCardMotion.Tall, WindowTall = 0.476f, WindowMiddle = Tall * 0.5f - 0.022f - WindowTall * 0.5f, WindowHalf = 0.218f, Corner = BasisShareCardMotion.Corner;
    private const float Footer = -0.249f, TileHalf = 0.039f, TitleSize = 0.46f, KindSize = 0.29f;
    private const int MostShown = 4, SheetSize = 512, IconsAcross = 4, MostPointsOfTrack = 128;
    private const float IconRoom = 1.3f;
    private const string Between = "  ·  ", SavedMark = "✓ ", FailedMark = "✗ ";
    private static readonly Vector2 footerAt = new Vector2(0.0515f, Footer), footerBox = new Vector2(0.327f, 0.1f), textBox = new Vector2(0.386f, 0.428f);
    private static readonly Color ink = new Color(0.98f, 0.984f, 0.992f), quiet = new Color(0.72f, 0.73f, 0.78f), savedColor = new Color(0.45f, 0.92f, 0.58f), failedColor = new Color(1f, 0.5f, 0.45f);
    private static readonly int sizeId = Shader.PropertyToID("_Size"), photoId = Shader.PropertyToID("_Photo"), tileId = Shader.PropertyToID("_Tile"), iconUvId = Shader.PropertyToID("_IconUv"), markId = Shader.PropertyToID("_Mark"), haloId = Shader.PropertyToID("_Halo"), clearId = Shader.PropertyToID("_Clear"), valueId = Shader.PropertyToID("_Value"), glowId = Shader.PropertyToID("_Glow"), itemsId = Shader.PropertyToID("_Items"), cropsId = Shader.PropertyToID("_Crops"), iconUvsId = Shader.PropertyToID("_IconUvs"), tintsId = Shader.PropertyToID("_Tints");
    private static readonly int[] itemIds = { Shader.PropertyToID("_Item0"), Shader.PropertyToID("_Item1"), Shader.PropertyToID("_Item2"), Shader.PropertyToID("_Item3") };
    private static readonly Color trackGlow = new Color(0.15f, 0.55f, 1.1f);

    private enum Window { Plain, Track, Switch }

    private readonly List<Line> lines = new();
    private Mesh writing;
    private ContentShareType type;
    private string payload, kind, sharer, named, message, reason;
    private Func<string> kindName;
    private Color tint = Color.white, messageColor;
    private Texture ownPicture;
    private bool described;

    /// <summary>A payload says what the card shows. Anything else gets its name and picture later, as they load.</summary>
    public void Describe(ContentShareType shareType, string content, Color color, Func<string> kindOf, string sharerName)
    {
        type = shareType;
        payload = content;
        tint = color;
        sharer = sharerName;
        described = true;
        face.SetColor(tintId, tint);
        face.SetVector(sizeId, new Vector4(Wide, Tall, Corner, Wide / 200f));
        face.SetVector(photoId, new Vector4(WindowMiddle, WindowHalf, WindowTall * 0.5f, 0.022f));
        face.SetVector(tileId, new Vector4(-WindowHalf + TileHalf, Footer, TileHalf, 0.014f));
        face.SetVector(iconUvId, IconUv(type));
        kindName = kindOf;
        Describe();
    }

    private void Describe()
    {
        if (!described) return;
        kind = kindName();
        Write();
    }

    public void SetName(string value)
    {
        named = value;
        Write();
    }

    /// <summary>Puts something in the place of the name for a while. Null brings the name back.</summary>
    public void SetMessage(string text, string why = null, bool? worked = null)
    {
        message = text == null ? null : (worked == null ? string.Empty : worked.Value ? SavedMark : FailedMark) + text;
        reason = why;
        messageColor = worked == null ? ink : worked.Value ? savedColor : failedColor;
        Write();
    }

    public void SetPicture(Texture2D picture)
    {
        ShowPicture(WithMips(picture), Cover(picture, WindowHalf * 2f, WindowTall), false);
    }

    private void ShowPicture(Texture picture, Vector4 crop, bool seeThrough)
    {
        if (ownPicture != picture) ForgetPicture();
        ownPicture = picture;
        face.SetTexture(pictureId, picture);
        face.SetVector(cropId, crop);
        face.SetFloat(clearId, seeThrough ? 1f : 0f);
        hasPicture = true;
    }

    private void ForgetPicture()
    {
        if (ownPicture == null) return;
        if (ownPicture is RenderTexture sheet) sheet.Release();
        Destroy(ownPicture);
        ownPicture = null;
    }

    private void Write()
    {
        if (!described) return;
        lines.Clear();
        string title = named, detail = kind;
        switch (type)
        {
            case ContentShareType.Folder:
                if (ContentShareFolder.TryRead(payload, out ContentShareFolder.Contents folder))
                {
                    title = BasisContentShareFolder.DisplayName(folder);
                    detail = kind + Between + (folder.Items.Count == 1 ? BasisLocalization.Get("content.share.card.item") : BasisLocalization.Get("content.share.card.items", folder.Items.Count));
                    face.SetFloat(markId, folder.Items.Count == 0 ? 1f : 0f);
                }
                break;
            case ContentShareType.Text:
                WriteText(ref title, ref detail);
                break;
            case ContentShareType.Setting:
                WriteSetting(ref title, ref detail);
                break;
        }
        if (string.IsNullOrEmpty(title)) (title, detail) = (kind, null);
        WriteFooter(title, detail);
        BasisShareCardWriting.Write(lines, Font, Letters, writing, Writing);
        written = Arrived ? 0f : LettersSeconds;
        lettersPlain = false;
    }

    private void WriteFooter(string title, string detail)
    {
        foreach (bool behind in new[] { false, true })
        {
            if (message != null)
            {
                bool tall = !string.IsNullOrEmpty(reason);
                lines.Add(new Line { Text = message, At = footerAt + new Vector2(0f, tall ? 0.029f : 0f), Box = footerBox, Size = TitleSize, Smallest = TitleSize * 0.65f, Color = messageColor, Align = TextAlignmentOptions.Left, Behind = behind });
                if (tall) lines.Add(new Line { Text = reason, At = footerAt + new Vector2(0f, -0.020f), Box = new Vector2(footerBox.x, 0.064f), Size = 0.25f, Smallest = 0.18f, Color = quiet, Align = TextAlignmentOptions.Left, Wraps = true, Behind = behind });
                continue;
            }
            bool alone = string.IsNullOrEmpty(detail);
            lines.Add(new Line { Text = title, At = footerAt + new Vector2(0f, alone ? 0f : TitleSize * 0.036f), Box = footerBox, Size = TitleSize, Smallest = TitleSize * 0.65f, Color = ink, Align = TextAlignmentOptions.Left, Behind = behind });
            if (!alone) lines.Add(new Line { Text = detail, At = footerAt + new Vector2(0f, -TitleSize * 0.053f), Box = footerBox, Size = KindSize, Smallest = KindSize * 0.8f, Color = quiet, Align = TextAlignmentOptions.Left, Behind = behind });
        }
    }

    private void WriteText(ref string title, ref string detail)
    {
        string said = (payload ?? string.Empty).Replace("\r\n", "\n").Trim();
        if (said.Length == 0) return;
        (string text, float size, bool cut) = BasisShareCardWriting.Fit(said, textBox, 0.80f, 0.33f, ink, Font);
        lines.Add(new Line { Text = text, At = new Vector2(0f, WindowMiddle), Box = textBox, Size = size, Color = ink, Align = cut ? TextAlignmentOptions.TopLeft : TextAlignmentOptions.Left, Wraps = true });
        if (!string.IsNullOrEmpty(sharer)) title = BasisLocalization.Get("content.share.card.from", sharer);
        if (cut) detail = kind + Between + BasisLocalization.Get("content.share.card.more");
        face.SetFloat(markId, 0f);
        face.SetFloat(haloId, 0.06f);
    }

    private void WriteSetting(ref string title, ref string detail)
    {
        if (!ContentShareSetting.TryRead(payload, out ContentShareSetting.Contents setting)) return;
        title = BasisContentShareSetting.DisplayTitle(setting);
        string value = null, what = null;
        float middle = WindowMiddle + 0.015f;
        if (setting.HasItems)
        {
            value = setting.Items.Count.ToString();
            what = BasisLocalization.Get("content.share.section.count");
        }
        else if (setting.ValueType == ContentShareSetting.BoolType)
        {
            bool on = setting.Value == ContentShareSetting.TrueText;
            value = BasisLocalization.Get(on ? "ui.on" : "ui.off");
            middle = WindowMiddle - 0.055f;
            SetWindow(Window.Switch);
            face.SetFloat(valueId, on ? 1f : 0f);
        }
        else if (setting.HasValue) value = string.IsNullOrEmpty(setting.ValueText) ? setting.Value : setting.ValueText;
        face.SetFloat(markId, value == null ? 1f : 0f);
        if (value == null)
        {
            if (!string.IsNullOrEmpty(setting.Path)) detail = setting.Path;
            return;
        }
        bool small = setting.ValueType == ContentShareSetting.BoolType;
        lines.Add(new Line { Text = value, At = new Vector2(0f, middle), Box = new Vector2(0.39f, small ? 0.1f : 0.2f), Size = small ? 0.62f : 1.1f, Smallest = 0.42f, Color = ink, Align = TextAlignmentOptions.Center, Wraps = !small });
        if (what != null) lines.Add(new Line { Text = what, At = new Vector2(0f, middle - 0.085f), Box = new Vector2(0.39f, 0.06f), Size = 0.36f, Smallest = 0.26f, Color = quiet, Align = TextAlignmentOptions.Center });
        if (!string.IsNullOrEmpty(setting.Path)) lines.Add(new Line { Text = setting.Path, At = new Vector2(0f, WindowMiddle - 0.195f), Box = new Vector2(0.39f, 0.06f), Size = 0.29f, Smallest = 0.2f, Color = quiet, Align = TextAlignmentOptions.Center });
    }

    private void SetWindow(Window window)
    {
        face.DisableKeyword("_WINDOW_TRACK");
        face.DisableKeyword("_WINDOW_SWITCH");
        if (window != Window.Plain) face.EnableKeyword(window == Window.Track ? "_WINDOW_TRACK" : "_WINDOW_SWITCH");
    }

    public void SetTrack(BasisShareTrack track)
    {
        if (track?.Points == null || track.Points.Length < 2 || track.Points.Length > MostPointsOfTrack) return;
        foreach (Vector3 point in track.Points) if (!(point.sqrMagnitude < 1e12f)) return;
        Texture2D drawn = track.Draw(new Vector2(WindowHalf * 2f, WindowTall), new Vector2(0.37f, 0.34f));
        ForgetPicture();
        ownPicture = drawn;
        face.SetTexture(pictureId, drawn);
        face.SetColor(glowId, trackGlow);
        face.SetFloat(markId, 0f);
        SetWindow(Window.Track);
    }

    /// <summary>Shows up to four things of a folder, the way a phone does, and their pictures as these load.</summary>
    public async Task LoadFolder(Func<ContentShareFolder.Item, CancellationToken, Task<Texture2D>> load, CancellationToken cancel)
    {
        if (!ContentShareFolder.TryRead(payload, out ContentShareFolder.Contents folder) || folder.Items.Count == 0) return;
        int count = Mathf.Min(folder.Items.Count, MostShown);
        Vector2 window = new Vector2(WindowHalf * 2f, WindowTall);
        const float gap = 0.014f;
        Vector2 cell = (window - Vector2.one * gap * 3f) * 0.5f;
        Vector4[] crops = new Vector4[MostShown], icons = new Vector4[MostShown], tints = new Vector4[MostShown];
        Texture2D[] loaded = new Texture2D[MostShown];
        Material sheet = new Material(Sheet);
        RenderTexture shown = new RenderTexture(SheetSize, SheetSize, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "Share Folder", useMipMap = true, autoGenerateMips = false, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, anisoLevel = 4 };
        sheet.SetVector(itemsId, new Vector4(count, window.x, window.y, gap));
        for (int i = 0; i < count; i++)
        {
            Color color = BasisContentSphere.TypeColor(folder.Items[i].Type).linear;
            tints[i] = new Vector4(color.r, color.g, color.b, 0f);
            icons[i] = IconUv(folder.Items[i].Type);
        }
        void Draw()
        {
            sheet.SetVectorArray(cropsId, crops);
            sheet.SetVectorArray(iconUvsId, icons);
            sheet.SetVectorArray(tintsId, tints);
            Graphics.Blit(null, shown, sheet, 0);
            shown.GenerateMips();
        }
        try
        {
            Draw();
            ShowPicture(shown, new Vector4(1f, 1f, 0f, 0f), true);
            for (int i = 0; i < count; i++)
            {
                Texture2D picture = await load(folder.Items[i], cancel);
                if (this == null || cancel.IsCancellationRequested)
                {
                    Destroy(picture);
                    return;
                }
                if (picture == null) continue;
                loaded[i] = picture;
                crops[i] = Cover(picture, cell.x, cell.y);
                tints[i].w = 1f;
                sheet.SetTexture(itemIds[i], picture);
                Draw();
            }
        }
        finally
        {
            foreach (Texture2D picture in loaded) Destroy(picture);
            Destroy(sheet);
        }
    }

    private static Vector4 Cover(Texture2D picture, float wide, float tall)
    {
        float aspect = (float)picture.width / Mathf.Max(picture.height, 1) / (wide / tall);
        Vector2 shown = new Vector2(Mathf.Min(1f, 1f / aspect), Mathf.Min(1f, aspect));
        return new Vector4(shown.x, shown.y, (1f - shown.x) * 0.5f, (1f - shown.y) * 0.5f);
    }

    /// <summary>Uploaded pictures come without mips and would shimmer. Takes the picture over.</summary>
    private static Texture2D WithMips(Texture2D picture)
    {
        if (picture.mipmapCount > 1 || !picture.isReadable || picture.format != TextureFormat.RGBA32) return picture;
        Texture2D smooth = new Texture2D(picture.width, picture.height, TextureFormat.RGBA32, true) { name = "Share Picture", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
        smooth.SetPixelData(picture.GetPixelData<byte>(0), 0);
        smooth.Apply(true, true);
        Destroy(picture);
        return smooth;
    }

    private static Vector4 IconUv(ContentShareType shared)
    {
        int place = shared switch
        {
            ContentShareType.Avatar => 0,
            ContentShareType.Prop => 1,
            ContentShareType.World => 2,
            ContentShareType.Server => 3,
            ContentShareType.Folder => 4,
            ContentShareType.Portal => 5,
            ContentShareType.Link => 6,
            ContentShareType.Setting => 8,
            ContentShareType.CameraPreset => 9,
            ContentShareType.DollyTrack => 10,
            _ => 7,
        };
        return new Vector4((place % IconsAcross + 0.5f) / IconsAcross, (place / IconsAcross + 0.5f) / IconsAcross, 1f / (IconRoom * IconsAcross), 1f / (IconRoom * IconsAcross));
    }
}
