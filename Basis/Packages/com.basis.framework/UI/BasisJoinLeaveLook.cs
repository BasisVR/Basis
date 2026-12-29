using System;
using System.Collections.Generic;
using System.Globalization;
using Basis.BasisUI;
using Basis.BasisUI.Styling;
using Basis.Scripts.Device_Management;
using Basis.Scripts.UI.UI_Panels;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Basis.Scripts.UI
{
    /// <summary>
    /// Draws the join and leave messages in the look of the loading bar. One mesh holds the plates and marks of all lines. It
    /// is only written while a line moves or fades.
    /// </summary>
    internal sealed class BasisJoinLeaveLook
    {
        // Millimetres, from the middle of the microphone icon.
        private const float PlateLeft = -20f, FirstLine = 33f, PlateHeight = 12f, PlateRadius = 5f, LineGap = 1.6f, PlateAlpha = 0.5f, PlateRim = 0.15f, MostText = 150f;
        private const float Inset = 3f, MarkSize = 7f, MarkGap = 2.6f, EndInset = 4f, LetterSize = 90f, LetterLine = 10.9f, EllipsisRoom = 8f;
        private const float Shadow = 8f, ShadowStrength = UiLook.PanelShadowStrength * 0.4f, LongestStep = 1f / 30f, SpringStep = 1f / 90f, RoomDelay = 0.4f, BurstGap = 2f;
        private const int Shapes = 6, Corners = 4, FadingLines = 3, LongestName = 64;
        internal const string JoinedKey = "notification.joined", LeftKey = "notification.left", MoreJoinedKey = "notification.moreJoined", MoreLeftKey = "notification.moreLeft";

        private enum Kind
        {
            Note,
            Joined,
            Left,
        }
        private sealed class Line
        {
            public TextMeshPro Text;
            public int Slot, More, NameStart, NameLength;
            public Kind Kind;
            public Color Mark;
            public double Since, Counted;
            public float Presence, Slide, SlideSpeed, Y, YSpeed, Width, WidthSpeed, WantedWidth, Height;
            public bool Used, Leaving, RightToLeft, Unpainted;
        }

        private readonly Transform _root;
        private readonly Mesh _mesh;
        private readonly MeshRenderer _renderer;
        private readonly Line[] _pool;
        private readonly List<Line> _lines;
        private readonly Vector3[] _positions;
        private readonly Color[] _colors;
        private readonly Vector4[] _places, _outlines, _finishes;
        private Color _plate, _dark, _light, _quiet;
        private double _last;
        private bool _up;

        public static BasisJoinLeaveLook Create(Transform parent, Vector3 parentPosition, int layer)
        {
            Material material = BasisLoadingBarLook.ShapeMaterial();
            return material != null ? new BasisJoinLeaveLook(parent, parentPosition, layer, material) : null;
        }

        private BasisJoinLeaveLook(Transform parent, Vector3 parentPosition, int layer, Material material)
        {
            GameObject shape = new GameObject("Look", typeof(MeshFilter), typeof(MeshRenderer)) { layer = layer };
            _root = shape.transform;
            _root.SetParent(parent, false);
            _root.localPosition = -parentPosition;
            _root.localScale = Vector3.one * 0.1f;

            _pool = new Line[Mathf.Max(BasisJoinLeaveNotification.MaxMessages, 1) + FadingLines];
            for (int slot = 0; slot < _pool.Length; slot++)
            {
                _pool[slot] = new Line { Slot = slot };
            }
            _lines = new List<Line>(_pool.Length);
            int corners = _pool.Length * Shapes * Corners;
            _positions = new Vector3[corners];
            _colors = new Color[corners];
            _places = new Vector4[corners];
            _outlines = new Vector4[corners];
            _finishes = new Vector4[corners];
            int[] triangles = new int[_pool.Length * Shapes * 6];
            for (int quad = 0; quad < _pool.Length * Shapes; quad++)
            {
                int at = quad * 6, first = quad * Corners;
                triangles[at] = triangles[at + 3] = first;
                triangles[at + 1] = first + 1;
                triangles[at + 2] = triangles[at + 4] = first + 2;
                triangles[at + 5] = first + 3;
            }

            _mesh = new Mesh { name = "Join And Leave", hideFlags = HideFlags.HideAndDontSave };
            _mesh.MarkDynamic();
            _mesh.SetVertices(_positions);
            _mesh.SetIndices(triangles, MeshTopology.Triangles, 0, false);
            _mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 600f);
            shape.GetComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = shape.GetComponent<MeshRenderer>();
            _renderer.sharedMaterial = material;
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.lightProbeUsage = LightProbeUsage.Off;
            _renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            _renderer.enabled = false;
        }

        public void Release()
        {
            if (_mesh != null)
            {
                Object.Destroy(_mesh);
            }
        }

        /// <summary>Somebody came or went. When there is no room for a line of their own they are counted in one.</summary>
        public void Announce(bool joined, string name, double now)
        {
            Kind kind = joined ? Kind.Joined : Kind.Left;
            Line counted = null, last = null;
            for (int index = 0; index < _lines.Count; index++)
            {
                Line line = _lines[index];
                if (line.Leaving || line.Kind != kind)
                {
                    continue;
                }
                if (line.More > 0)
                {
                    counted = line;
                }
                else
                {
                    last = line;
                }
            }
            bool full = Standing() >= Limit;
            if (counted == null && full && last != null)
            {
                counted = last;
                counted.More = 1;
            }
            if (counted != null && (full || now - counted.Counted < BurstGap))
            {
                counted.More++;
                counted.Since = counted.Counted = now;
                string number = counted.More.ToString(CultureInfo.InvariantCulture);
                string more = BasisLocalization.Get(joined ? MoreJoinedKey : MoreLeftKey);
                Write(counted, more, number);
                return;
            }

            Line added = Add(now);
            added.Kind = kind;
            Write(added, BasisLocalization.Get(joined ? JoinedKey : LeftKey), Shorten(name, LongestName));
            Settle(added);
        }

        public void Note(string message, Color color, double now)
        {
            Line line = Add(now);
            line.Kind = Kind.Note;
            line.Mark = color;
            line.NameStart = line.NameLength = 0;
            line.RightToLeft = BasisLoadingBarLook.IsRightToLeft(message);
            Fit(line, message ?? string.Empty, true);
            Settle(line);
        }

        private int Limit => Mathf.Clamp(BasisJoinLeaveNotification.MaxMessages, 1, _pool.Length - FadingLines);

        private int Standing()
        {
            int standing = 0;
            for (int index = 0; index < _lines.Count; index++)
            {
                standing += _lines[index].Leaving ? 0 : 1;
            }
            return standing;
        }

        private Line Add(double now)
        {
            if (_lines.Count == 0)
            {
                Begin(now);
            }
            for (int index = 0; index < _lines.Count && Standing() >= Limit; index++)
            {
                _lines[index].Leaving = true;
            }
            if (_lines.Count >= _pool.Length)
            {
                Free(0);
            }
            Line line = Array.Find(_pool, free => !free.Used);
            if (line.Text == null)
            {
                line.Text = NewText();
            }
            line.Text.gameObject.SetActive(true);
            line.Used = true;
            line.Leaving = false;
            line.More = 0;
            line.Since = line.Counted = now;
            _lines.Add(line);
            return line;
        }

        private void Begin(double now)
        {
            _last = now;
            _renderer.enabled = true;
            // A screen ends just below the icon, in a headset the space above it is where people look.
            _up = BasisDeviceManagement.IsUserInDesktop();
            UiStylePalette palette = UiStyleSettings.GetActivePalette();
            _plate = palette != null ? UiLook.PanelColor(palette) : new Color(0.06f, 0.06f, 0.08f, 1f);
            _plate.a = PlateAlpha;
            _dark = palette != null ? palette.BlackColor : Color.black;
            _light = palette != null ? palette.WhiteColor : Color.white;
            _quiet = Color.Lerp(_dark, _light, 0.9f);
            _dark.a = _light.a = _quiet.a = 1f;
        }

        /// <summary>A new line starts at its place, the others make room for it first.</summary>
        private void Settle(Line line)
        {
            line.Presence = _lines.Count > 1 && !UiLook.ReducedMotion ? -RoomDelay : 0f;
            line.Slide = UiLook.ReducedMotion ? 0f : -UiLook.TooltipSlide;
            line.Y = FirstLine + (line.Height - PlateHeight) * 0.5f;
            line.Width = line.WantedWidth;
            line.SlideSpeed = line.YSpeed = line.WidthSpeed = 0f;
        }

        private TextMeshPro NewText()
        {
            GameObject holder = new GameObject("Text", typeof(RectTransform)) { layer = _root.gameObject.layer };
            holder.transform.SetParent(_root, false);
            TextMeshPro text = holder.AddComponent<TextMeshPro>();
            BasisLoadingBarLook.Dress(text);
            text.rectTransform.anchorMin = text.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            // Names come from other people, they are letters here and nothing else.
            text.richText = false;
            text.parseCtrlCharacters = false;
            text.enableAutoSizing = false;
            text.fontSize = LetterSize;
            return text;
        }

        private void Write(Line line, string template, string name)
        {
            int at = template.IndexOf("{0}", StringComparison.Ordinal);
            line.RightToLeft = BasisLoadingBarLook.IsRightToLeft(template);
            line.NameStart = Mathf.Max(at, 0);
            line.NameLength = at < 0 ? 0 : name.Length;
            Fit(line, at < 0 ? template : string.Concat(template.Substring(0, at), name, template.Substring(at + 3)), false);
        }

        private void Fit(Line line, string message, bool wraps)
        {
            TextMeshPro text = line.Text;
            text.textWrappingMode = wraps ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            text.overflowMode = wraps ? TextOverflowModes.Ellipsis : TextOverflowModes.Overflow;
            text.alignment = line.RightToLeft ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft;
            text.rectTransform.pivot = new Vector2(line.RightToLeft ? 1f : 0f, 0.5f);
            text.rectTransform.sizeDelta = new Vector2(MostText, wraps ? LetterLine * 2f + 1f : LetterLine + 1f);
            float width = Measure(text, message);
            if (!wraps && width > MostText && line.NameLength > 1)
            {
                int end = line.NameStart + line.NameLength, cut = Cut(text, line.NameStart, end, width - MostText + EllipsisRoom);
                line.NameLength = cut - line.NameStart + 1;
                message = string.Concat(message.Substring(0, cut), "\u2026", message.Substring(end));
                width = Measure(text, message);
            }
            line.Height = PlateHeight + Mathf.Clamp(text.textInfo.lineCount - 1, 0, 1) * LetterLine;
            line.WantedWidth = Inset + MarkSize + MarkGap + Mathf.Min(width, MostText) + EndInset;
            line.Unpainted = true;
        }

        private static float Measure(TextMeshPro text, string message)
        {
            text.text = message;
            text.ForceMeshUpdate(true);
            float width = 0f;
            for (int index = 0; index < text.textInfo.lineCount; index++)
            {
                Extents extents = text.textInfo.lineInfo[index].lineExtents;
                width = Mathf.Max(width, extents.max.x - extents.min.x);
            }
            return width;
        }

        /// <summary>Where a name has to end for the text to become this much shorter. The word behind it stays readable.</summary>
        private static int Cut(TextMeshPro text, int start, int end, float excess)
        {
            TMP_CharacterInfo[] letters = text.textInfo.characterInfo;
            float nameEnd = 0f;
            bool found = false;
            for (int index = text.textInfo.characterCount - 1; index >= 0; index--)
            {
                int at = letters[index].index;
                if (at < start || at >= end)
                {
                    continue;
                }
                if (!found)
                {
                    nameEnd = letters[index].xAdvance;
                    found = true;
                }
                if (nameEnd - letters[index].origin >= excess)
                {
                    return Mathf.Max(WholeLetter(text.text, at), start);
                }
            }
            return start;
        }

        private static string Shorten(string name, int most)
        {
            return name.Length <= most ? name : name.Substring(0, WholeLetter(name, most)) + "\u2026";
        }

        /// <summary>Steps back so that a letter made of several characters is not cut in half.</summary>
        internal static int WholeLetter(string text, int at)
        {
            while (at > 0 && at < text.Length && (char.IsLowSurrogate(text[at]) || text[at] == '\u200D' || text[at - 1] == '\u200D' ||
                   CharUnicodeInfo.GetUnicodeCategory(text[at]) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark))
            {
                at--;
            }
            return at;
        }

        public void Simulate(double now)
        {
            if (_lines.Count == 0)
            {
                return;
            }
            float step = Mathf.Clamp((float)(now - _last), 0f, LongestStep);
            _last = now;
            bool still = UiLook.ReducedMotion, moved = false;
            float next = FirstLine - PlateHeight * 0.5f;
            for (int index = _lines.Count - 1; index >= 0; index--)
            {
                Line line = _lines[index];
                line.Leaving |= now - line.Since >= BasisJoinLeaveNotification.MessageDuration - UiLook.FadeOut;
                float before = line.Presence;
                line.Presence = Mathf.MoveTowards(before, line.Leaving ? 0f : 1f, step / (line.Leaving ? UiLook.FadeOut : UiLook.FadeIn));
                if (line.Leaving && line.Presence <= 0f)
                {
                    Free(index);
                    moved = true;
                    continue;
                }
                if (!line.Leaving)
                {
                    moved |= Calm(ref line.Y, ref line.YSpeed, next + line.Height * 0.5f, step, still);
                    next += line.Height + LineGap;
                }
                moved |= Calm(ref line.Width, ref line.WidthSpeed, line.WantedWidth, step, still);
                if (line.Presence > 0f)
                {
                    moved |= Calm(ref line.Slide, ref line.SlideSpeed, 0f, step, still);
                }
                moved |= before != line.Presence;
                if (before != line.Presence || line.Unpainted)
                {
                    line.Unpainted = false;
                    moved = true;
                    Paint(line);
                }
            }
            if (moved)
            {
                Draw();
            }
        }

        private void Free(int index)
        {
            Line line = _lines[index];
            _lines.RemoveAt(index);
            line.Used = false;
            line.Text.gameObject.SetActive(false);
            Array.Clear(_colors, line.Slot * Shapes * Corners, Shapes * Corners);
            Array.Clear(_finishes, line.Slot * Shapes * Corners, Shapes * Corners);
            _renderer.enabled = _lines.Count > 0;
        }

        /// <summary>Brings a number to where it belongs without going past. False once it rests there.</summary>
        internal static bool Calm(ref float value, ref float speed, float goal, float left, bool still)
        {
            if (value == goal && speed == 0f)
            {
                return false;
            }
            while (left > 0f && !still)
            {
                float step = Mathf.Min(left, SpringStep);
                speed += ((goal - value) * UiLook.DrawerStiffness - speed * UiLook.CalmDamping) * step;
                value += speed * step;
                left -= step;
            }
            if (still || (Mathf.Abs(goal - value) < 0.02f && Mathf.Abs(speed) < 0.2f))
            {
                value = goal;
                speed = 0f;
            }
            return true;
        }

        private void Paint(Line line)
        {
            float alpha = Mathf.Clamp01(line.Presence);
            Color32 strong = Drawn(_light, alpha), quiet = line.NameLength > 0 ? Drawn(_quiet, alpha) : strong;
            TMP_TextInfo info = line.Text.textInfo;
            for (int index = 0; index < info.characterCount; index++)
            {
                TMP_CharacterInfo letter = info.characterInfo[index];
                if (!letter.isVisible)
                {
                    continue;
                }
                Color32 color = letter.index >= line.NameStart && letter.index < line.NameStart + line.NameLength ? strong : quiet;
                Color32[] colors = info.meshInfo[letter.materialReferenceIndex].colors32;
                int first = letter.vertexIndex;
                colors[first] = colors[first + 1] = colors[first + 2] = colors[first + 3] = color;
            }
            line.Text.UpdateVertexData(TMP_VertexDataUpdateFlags.Colors32);
        }

        private void Draw()
        {
            for (int index = 0; index < _lines.Count; index++)
            {
                Line line = _lines[index];
                float alpha = Mathf.Clamp01(line.Presence), y = _up ? line.Y : -line.Y, left = PlateLeft + line.Slide, right = left + line.Width;
                float markX = line.RightToLeft ? right - Inset - MarkSize * 0.5f : left + Inset + MarkSize * 0.5f;
                float textX = line.RightToLeft ? right - Inset - MarkSize - MarkGap : left + Inset + MarkSize + MarkGap;
                line.Text.rectTransform.localPosition = new Vector3(textX, y, 0f);

                int shape = line.Slot * Shapes;
                Place(shape, left + line.Width * 0.5f, y, line.Width, line.Height, PlateRadius, 0f, 0f, Shadow, ShadowStrength * alpha, PlateRim, _plate, _plate.a * alpha);
                Place(shape + 1, markX, y, MarkSize + 1f, MarkSize + 1f, MarkSize * 0.5f + 0.5f, 0f, 0f, 0f, 0f, 0f, _dark, 0.6f * alpha);
                bool went = line.Kind == Kind.Left, note = line.Kind == Kind.Note;
                Color mark = note ? line.Mark : went ? _light : UiColors.Or(UiPaletteStyle.SuccessColor, UiLook.StandardFillEnd);
                Place(shape + 2, markX, y, MarkSize, MarkSize, MarkSize * 0.5f, went ? 0.7f : 0f, 0f, 0f, 0f, 0f, mark, alpha);

                // The arrow points at the text for somebody who came and away from it for somebody who went.
                float way = went == line.RightToLeft ? 1f : -1f, tip = markX + way * 1.7f;
                Color arrow = went ? _light : _dark;
                float shown = note ? 0f : alpha;
                Place(shape + 3, markX, y, 3.8f, 0.9f, 0.45f, 0f, 0f, 0f, 0f, 0f, arrow, shown);
                Place(shape + 4, tip - way * 0.72f, y + 0.72f, 2.7f, 0.9f, 0.45f, 0f, -45f * way, 0f, 0f, 0f, arrow, shown);
                Place(shape + 5, tip - way * 0.72f, y - 0.72f, 2.7f, 0.9f, 0.45f, 0f, 45f * way, 0f, 0f, 0f, arrow, shown);
            }
            _mesh.SetVertices(_positions, 0, _positions.Length, MeshUpdateFlags.DontRecalculateBounds);
            _mesh.SetColors(_colors);
            _mesh.SetUVs(0, _places);
            _mesh.SetUVs(1, _outlines);
            _mesh.SetUVs(2, _finishes);
        }

        /// <summary>Mesh colours reach the shader as they are, a canvas would convert them.</summary>
        private static Color Drawn(Color color, float alpha)
        {
            Color drawn = QualitySettings.activeColorSpace == ColorSpace.Linear ? color.linear : color;
            drawn.a = alpha;
            return drawn;
        }

        private void Place(int shape, float x, float y, float width, float height, float radius, float ring, float angle, float soft, float shadow, float rim, Color color, float alpha)
        {
            float halfWidth = width * 0.5f, halfHeight = height * 0.5f, margin = soft * 1.4f + 1f;
            float cos = Mathf.Cos(angle * Mathf.Deg2Rad), sin = Mathf.Sin(angle * Mathf.Deg2Rad);
            Color drawn = Drawn(color, alpha);
            for (int corner = 0; corner < Corners; corner++)
            {
                float px = (corner is 1 or 2 ? 1f : -1f) * (halfWidth + margin), py = (corner >= 2 ? 1f : -1f) * (halfHeight + margin);
                int index = shape * Corners + corner;
                _positions[index] = new Vector3(x + px * cos - py * sin, y + px * sin + py * cos, 0f);
                _colors[index] = drawn;
                _places[index] = new Vector4(px, py, halfWidth, halfHeight);
                _outlines[index] = new Vector4(radius, ring, 0f, 0f);
                _finishes[index] = new Vector4(soft, shadow, rim, 1f);
            }
        }
    }
}
