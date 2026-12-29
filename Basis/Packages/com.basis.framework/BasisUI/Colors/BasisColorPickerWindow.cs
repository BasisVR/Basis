using System;
using System.Collections.Generic;
using Basis.BasisUI.Styling;
using Basis.BTween;
using Basis.Scripts.UI;
using TMPro;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Basis.BasisUI
{
    /// <summary>
    /// The one window every colour is chosen in. The menu takes the colour while it is dragged, and it is saved when the pointer
    /// lets go. Cancel puts back what was there when the window opened, Done, Close and a press beside it keep the new one.
    /// </summary>
    [AutoStaticsCleanup]
    public partial class BasisColorPickerWindow : MonoBehaviour
    {
        /// <summary>In front of the page and behind the questions, which are at -5.</summary>
        private const float Depth = -3f;
        private const string PlaceKey = "ColorPicker";
        private const float Width = 860f, WidthWithOpacity = 940f, Height = 620f, Margin = 32f, Gap = 20f;
        private const float SquareSize = 400f, StripWidth = 56f, ButtonHeight = 62f;
        private const int SquareTexels = 64, StripTexels = 128;

        /// <summary>Of the time that passes, the share new colours may take up while one is dragged.</summary>
        private const float ApplyShare = 0.2f;

        private static BasisColorPickerWindow _instance;

        private BasisUiColor _color;
        private UiHsvColor _now;
        private string _before;
        private Color _colorBefore;
        private bool _changed, _untried;
        private float _nextTry;

        private BasisMenuPanel _panel;
        private GameObject _beside;
        private RectTransform _content;
        private BaseUiStyleComponent[] _parts;

        private BasisColorField _square, _hue, _opacity;
        private Image _squareMark, _hueMark, _opacityMark;
        private BasisColorSwatch _swatchNow;
        private readonly List<BasisColorSwatch> _recent = new List<BasisColorSwatch>();
        private PanelTextField _hex;
        private GameObject _warning, _recentArea;
        private Color _better;

        private Texture2D _squareTexture, _hueTexture, _opacityTexture;
        private Color32[] _squareTexels, _opacityTexels;
        private float _drawnHue = -1f;

        /// <summary>Opens the window for a colour. False when there is no menu to open it in.</summary>
        public static bool Open(BasisUiColor color)
        {
            BasisMenuInstance menu = BasisMainMenu.Instance != null ? BasisMainMenu.Instance.MenuObjectInstance : null;
            if (color == null || menu == null || menu.PanelRoot == null)
            {
                return false;
            }
            Close();

            string title = BasisLocalization.Get(color.TitleKey);
            BasisMenuPanel.PanelData data = new BasisMenuPanel.PanelData
            {
                Title = title,
                PanelSize = new Vector2(color.HasOpacity ? WidthWithOpacity : Width, Height),
                PanelPosition = new Vector3(0f, 30f, Depth),
            };
            BasisMenuPanel panel = BasisMenuPanel.CreateNew(data, menu.PanelRoot, BasisMenuPanel.PanelStyles.Page);
            if (panel == null)
            {
                return false;
            }
            panel.SetLayer(BasisMenuPanel.PanelLayer.Window);

            BasisColorPickerWindow window = panel.gameObject.AddComponent<BasisColorPickerWindow>();
            window._panel = panel;
            window._color = color;
            window._before = color.Binding.RawValue ?? string.Empty;
            window._colorBefore = BasisUiColors.Shown(color);
            window._now = new UiHsvColor(window._colorBefore);
            window.CreateBeside(menu.PanelRoot);
            window.Build();
            panel.transform.SetAsLastSibling();
            panel.OnInstanceReleased += window.OnPanelReleased;
            _instance = window;

            BasisPanelMoveHandle.Attach(panel, PlaceKey);
            UIAnimations.PopIn(panel);
            return true;
        }

        public static void Close()
        {
            BasisColorPickerWindow window = _instance;
            if (window != null && window._panel != null && !window._panel.IsReleased)
            {
                window._panel.ReleaseInstance();
            }
        }

        // ---- What is in it ----

        private void Build()
        {
            _content = _panel.Descriptor.ContentParent;
            float x = Margin;

            _square = CreateField(_content, "Shade", new Rect(x, 0f, SquareSize, SquareSize), false);
            _squareTexture = CreateTexture(_square, SquareTexels, SquareTexels);
            _squareTexels = new Color32[SquareTexels * SquareTexels];
            _squareMark = CreateMark(_square, new Vector2(40f, 40f));
            _square.Moved = () =>
            {
                _now.Saturation = _square.Position.x;
                _now.Value = _square.Position.y;
                Touch();
            };
            x += SquareSize + Gap;

            _hue = CreateField(_content, "Hue", new Rect(x, 0f, StripWidth, SquareSize), true);
            _hueTexture = CreateTexture(_hue, 1, StripTexels);
            DrawHues();
            _hueMark = CreateMark(_hue, new Vector2(StripWidth + 12f, 22f));
            _hue.Moved = () =>
            {
                _now.Hue = _hue.Position.y;
                Touch();
            };
            x += StripWidth + Gap;

            if (_color.HasOpacity)
            {
                _opacity = CreateField(_content, "Opacity", new Rect(x, 0f, StripWidth, SquareSize), true);
                _opacityTexture = CreateTexture(_opacity, 4, StripTexels);
                _opacityTexels = new Color32[4 * StripTexels];
                _opacityMark = CreateMark(_opacity, new Vector2(StripWidth + 12f, 22f));
                _opacity.Moved = () =>
                {
                    _now.Alpha = _opacity.Position.y;
                    Touch();
                };
                x += StripWidth + Gap;
            }

            float right = _panel.Data.PanelSize.x - Margin, width = right - x, half = (width - 8f) * 0.5f;
            CreateLabel("settings.uiColors.before", new Rect(x, 0f, half, 30f));
            CreateLabel("settings.uiColors.now", new Rect(x + half + 8f, 0f, half, 30f));
            BasisColorSwatch old = CreateSwatch("Before", new Rect(x, 34f, half, 76f));
            old.Color = _colorBefore;
            old.MakeButton(old.gameObject, () => Take(_colorBefore));
            _swatchNow = CreateSwatch("Now", new Rect(x + half + 8f, 34f, half, 76f));
            _swatchNow.Frame.color = new Color(1f, 1f, 1f, 0.35f);

            CreateLabel("settings.uiStyle.hex", new Rect(x, 122f, width, 30f));
            _hex = PanelTextField.CreateNew(_content);
            Place(_hex.rectTransform, new Rect(x, 156f, width, 60f));
            _hex.Descriptor.SetTooltip(BasisLocalization.Get("settings.uiColors.hex.tooltip"));
            _hex.ExcludeFromShare = true;
            if (_hex._inputField != null)
            {
                ShowFieldOnly(_hex);
                _hex._inputField.characterLimit = 9;
            }
            _hex.OnValueChanged += TakeTyped;

            Rect lower = new Rect(x, 228f, width, SquareSize - 228f);
            BuildRecent(lower);
            BuildWarning(lower);
            BuildButtons(new Rect(Margin, SquareSize + Gap, right - Margin, ButtonHeight));

            foreach (BasisColorField field in new[] { _square, _hue, _opacity })
            {
                if (field != null)
                {
                    field.Pressed = FindParts;
                    field.Released = Save;
                }
            }
            ShowNow();
        }

        /// <summary>The text field without the card and the title line it comes in.</summary>
        private static void ShowFieldOnly(PanelTextField field)
        {
            Transform root = field.transform;
            RectTransform input = (RectTransform)field._inputField.transform;
            input.SetParent(root, false);
            foreach (Transform part in root)
            {
                part.gameObject.SetActive(part == input);
            }
            foreach (Behaviour part in root.GetComponents<Behaviour>())
            {
                if (part is Graphic || part is ILayoutController)
                {
                    part.enabled = false;
                }
            }
            BasisColorSwatch.Stretch(input, 0f);
        }

        private GameObject CreateArea(string name, Rect place)
        {
            GameObject made = new GameObject(name, typeof(RectTransform)) { layer = gameObject.layer };
            made.transform.SetParent(_content, false);
            Place((RectTransform)made.transform, place);
            return made;
        }

        private void BuildRecent(Rect place)
        {
            const float gap = 8f;
            const int columns = 4, rows = BasisUiColorRules.RecentCount / columns;
            List<Color> colors = BasisUiColorRules.ReadRecent(BasisSettingsDefaults.UIColorRecent.RawValue);
            _recentArea = CreateArea("Recent", place);
            if (colors.Count == 0)
            {
                return;
            }
            CreateLabel("settings.uiColors.recent", new Rect(0f, 0f, place.width, 30f), _recentArea.transform);
            Rect area = new Rect(0f, 34f, place.width, place.height - 34f);
            float width = (area.width - gap * (columns - 1)) / columns, height = (area.height - gap * (rows - 1)) / rows;
            for (int Index = 0; Index < colors.Count; Index++)
            {
                Color color = colors[Index];
                Rect spot = new Rect(area.x + Index % columns * (width + gap), area.y + Index / columns * (height + gap), width, height);
                BasisColorSwatch swatch = CreateSwatch("Recent " + (Index + 1), spot, _recentArea.transform);
                swatch.Color = color;
                swatch.MakeButton(swatch.gameObject, () => Take(color));
                _recent.Add(swatch);
            }
        }

        private void BuildWarning(Rect area)
        {
            _warning = CreateArea("Hard To Read", area);
            float textHeight = area.height - ButtonHeight - 10f;
            TextMeshProUGUI text = CreateLabel("settings.uiColors.warning", new Rect(0f, 0f, area.width, textHeight), _warning.transform);
            text.textWrappingMode = TextWrappingModes.Normal;
            CreateButton("settings.uiColors.warning.fix", new Rect(0f, textHeight + 10f, area.width, ButtonHeight), PanelButton.ButtonStyles.Default, () => Take(_better), _warning.transform);
        }

        private void BuildButtons(Rect area)
        {
            float width = (area.width - Gap * 2f) / 3f;
            CreateButton("ui.reset", new Rect(area.x, area.y, width, area.height), PanelButton.ButtonStyles.Default, ResetColor);
            CreateButton("ui.cancel", new Rect(area.x + width + Gap, area.y, width, area.height), PanelButton.ButtonStyles.Default, Cancel);
            CreateButton("settings.uiColors.done", new Rect(area.x + (width + Gap) * 2f, area.y, width, area.height), PanelButton.ButtonStyles.StandardButton, Close);
        }

        private void CreateButton(string textKey, Rect place, string style, Action pressed, Transform parent = null)
        {
            PanelButton button = PanelButton.CreateNew(style, parent != null ? parent : _content);
            button.Descriptor.SetTitle(BasisLocalization.Get(textKey));
            button.ExcludeFromShare = true;
            button.OnClicked += pressed;
            Place(button.rectTransform, place);
        }

        private TextMeshProUGUI CreateLabel(string textKey, Rect place, Transform parent = null)
        {
            GameObject made = new GameObject(textKey, typeof(RectTransform)) { layer = gameObject.layer };
            made.transform.SetParent(parent != null ? parent : _content, false);
            Place((RectTransform)made.transform, place);
            TextMeshProUGUI label = made.AddComponent<TextMeshProUGUI>();
            made.AddComponent<UiStyleLabel>().SetStyle(BasisWorldPanelKit.StyleSubtitle);
            label.alignment = TextAlignmentOptions.Left;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.enableAutoSizing = true;
            label.fontSizeMax = 24f;
            label.fontSizeMin = 15f;
            label.raycastTarget = false;
            label.text = BasisLocalization.Get(textKey);
            return label;
        }

        private BasisColorSwatch CreateSwatch(string name, Rect place, Transform parent = null)
        {
            BasisColorSwatch swatch = BasisColorSwatch.Create(parent != null ? parent : _content, name);
            Place(swatch.Rect, place);
            return swatch;
        }

        internal static BasisColorField CreateField(Transform parent, string name, Rect place, bool strip)
        {
            GameObject made = new GameObject(name, typeof(RectTransform)) { layer = parent.gameObject.layer };
            made.transform.SetParent(parent, false);
            Place((RectTransform)made.transform, place);
            RawImage image = BasisColorSwatch.Add<RawImage>(made);
            // A press a little beside the field was meant for it.
            image.raycastPadding = new Vector4(-8f, -8f, -8f, -8f);
            BasisColorField field = made.AddComponent<BasisColorField>();
            field.IsStrip = strip;
            field.transition = Selectable.Transition.None;
            return field;
        }

        private static Texture2D CreateTexture(BasisColorField field, int width, int height)
        {
            Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "Colour Picker " + field.name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave,
            };
            field.GetComponent<RawImage>().texture = texture;
            return texture;
        }

        /// <summary>A ring of white in one of black, so that it is seen on any colour. The middle shows the colour itself.</summary>
        internal static Image CreateMark(BasisColorField field, Vector2 size)
        {
            RectTransform outer = CreateLayer(field.transform, "Mark", Color.black, 0f, out _);
            outer.anchorMin = outer.anchorMax = new Vector2(0.5f, 0.5f);
            outer.sizeDelta = size;
            CreateLayer(outer, "White", Color.white, 2f, out _);
            CreateLayer(outer, "Colour", Color.white, 6f, out Image middle);
            field.Mark = outer;
            return middle;
        }

        private static RectTransform CreateLayer(Transform parent, string name, Color color, float inset, out Image image)
        {
            GameObject made = new GameObject(name, typeof(RectTransform)) { layer = parent.gameObject.layer };
            RectTransform rect = (RectTransform)made.transform;
            rect.SetParent(parent, false);
            BasisColorSwatch.Stretch(rect, inset);
            image = BasisColorSwatch.Add<Image>(made);
            image.sprite = BasisWorldPanelKit.RoundedSprite;
            image.type = Image.Type.Sliced;
            image.color = color;
            image.raycastTarget = false;
            return rect;
        }

        /// <summary>Counted from the upper left corner of the parent.</summary>
        private static void Place(RectTransform rect, Rect place)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(place.x, -place.y);
            rect.sizeDelta = place.size;
        }

        // ---- Choosing ----

        private void FindParts() => _parts = BasisUiColors.FindParts();

        /// <summary>The colour was moved. The menu takes it with the next frame it has time for.</summary>
        private void Touch()
        {
            _changed = true;
            _untried = true;
            ShowNow();
        }

        private void Update()
        {
            if (!_untried || Time.unscaledTime < _nextTry)
            {
                return;
            }
            float began = Time.realtimeSinceStartup;
            TryNow();
            _nextTry = Time.unscaledTime + (Time.realtimeSinceStartup - began) / ApplyShare;
        }

        private void TryNow()
        {
            _untried = false;
            if (_parts == null)
            {
                FindParts();
            }
            BasisUiColors.Try(_color, _now.Color, _parts);
        }

        /// <summary>Let go: the last colour is applied and saved.</summary>
        private void Save()
        {
            if (!_changed)
            {
                return;
            }
            if (_untried)
            {
                TryNow();
            }
            BasisUiColors.Keep(_color, UiColorMath.Write(_now.Color));
            ShowWarning();
        }

        /// <summary>A whole colour at once, from a swatch or typed.</summary>
        private void Take(Color color)
        {
            if (!_color.HasOpacity)
            {
                color.a = 1f;
            }
            _now.Set(color);
            FindParts();
            Touch();
            Save();
        }

        private void TakeTyped(string text)
        {
            if (UiColorMath.TryParse(text, out Color typed) && !UiColorMath.Same(typed, _now.Color))
            {
                Take(typed);
                return;
            }
            ShowHex();
        }

        private void ResetColor()
        {
            Return(string.Empty);
        }

        private void Cancel()
        {
            Return(_before);
            Close();
        }

        private void Return(string saved)
        {
            _untried = false;
            _changed = false;
            BasisUiColors.Keep(_color, saved);
            _now.Set(BasisUiColors.Shown(_color));
            ShowNow();
            ShowWarning();
        }

        // ---- Showing ----

        private void ShowNow()
        {
            Color color = _now.Color, solid = color, hue = Color.HSVToRGB(_now.Hue, 1f, 1f);
            solid.a = 1f;
            _square.Show(new Vector2(_now.Saturation, _now.Value));
            _hue.Show(new Vector2(0.5f, _now.Hue));
            _squareMark.color = solid;
            _hueMark.color = hue;
            _swatchNow.Color = color;
            DrawSquare(hue);
            if (_opacity != null)
            {
                _opacity.Show(new Vector2(0.5f, _now.Alpha));
                _opacityMark.color = solid;
                DrawOpacity(solid);
            }
            ShowHex();
            ShowWarning();
        }

        private void ShowHex()
        {
            if (_hex != null && _hex._inputField != null && !_hex._inputField.isFocused)
            {
                _hex.SetValueWithoutNotify(UiColorMath.Show(_now.Color));
            }
        }

        /// <summary>The warning takes the place of the recent colours, so that nothing moves under the pointer.</summary>
        private void ShowWarning()
        {
            if (_warning == null)
            {
                return;
            }
            bool poor = BasisUiColors.IsPoor(_color, _now.Color, out _better);
            if (_warning.activeSelf != poor)
            {
                _warning.SetActive(poor);
            }
            if (_recentArea.activeSelf == poor)
            {
                _recentArea.SetActive(!poor);
            }
        }

        private void DrawSquare(Color hue)
        {
            if (_drawnHue == _now.Hue)
            {
                return;
            }
            _drawnHue = _now.Hue;
            const float last = SquareTexels - 1;
            for (int y = 0; y < SquareTexels; y++)
            {
                float value = y / last;
                for (int x = 0; x < SquareTexels; x++)
                {
                    Color texel = Color.Lerp(Color.white, hue, x / last) * value;
                    texel.a = 1f;
                    _squareTexels[y * SquareTexels + x] = texel;
                }
            }
            _squareTexture.SetPixels32(_squareTexels);
            _squareTexture.Apply(false);
        }

        private void DrawHues()
        {
            Color32[] texels = new Color32[StripTexels];
            for (int y = 0; y < StripTexels; y++)
            {
                texels[y] = Color.HSVToRGB(y / (StripTexels - 1f), 1f, 1f);
            }
            _hueTexture.SetPixels32(texels);
            _hueTexture.Apply(false);
        }

        /// <summary>The colour over light and dark squares, the way it lies over the menu at each height.</summary>
        private void DrawOpacity(Color solid)
        {
            const int cell = 4;
            for (int y = 0; y < StripTexels; y++)
            {
                float alpha = y / (StripTexels - 1f);
                for (int x = 0; x < 4; x++)
                {
                    Color under = (x / 2 + y / cell) % 2 == 0 ? new Color(0.35f, 0.35f, 0.35f) : new Color(0.65f, 0.65f, 0.65f);
                    Color texel = Color.Lerp(under, solid, alpha);
                    texel.a = 1f;
                    _opacityTexels[y * 4 + x] = texel;
                }
            }
            _opacityTexture.SetPixels32(_opacityTexels);
            _opacityTexture.Apply(false);
        }

        // ---- Closing ----

        /// <summary>An unseen canvas under the window and over the page, which takes every press that misses the window.</summary>
        private void CreateBeside(Transform root)
        {
            BasisMenuPanel.PanelData page = BasisMenuPanel.PanelData.Standard(null);
            _beside = new GameObject("Beside Colour Picker", typeof(RectTransform));
            _beside.SetActive(false);
            _beside.layer = _panel.gameObject.layer;
            RectTransform rect = (RectTransform)_beside.transform;
            rect.SetParent(root, false);
            rect.sizeDelta = page.PanelSize;
            rect.localPosition = page.PanelPosition + new Vector3(0f, 0f, Depth * 0.5f);
            Canvas canvas = _beside.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = (int)BasisMenuPanel.PanelLayer.Window - 1;
            _beside.AddComponent<BasisGraphicUIRayCaster>().Canvas = canvas;
            BasisColorSwatch.Add<Image>(_beside).color = Color.clear;
            _beside.AddComponent<BasisColorPickerBeside>();
            _beside.SetActive(true);
            // The second half of a double press must not shut what the first one opened.
            BasisPanelInputDelay.Arm(_beside);
        }

        private void OnPanelReleased()
        {
            if (_instance == this)
            {
                _instance = null;
            }
            if (_beside != null)
            {
                Destroy(_beside);
                _beside = null;
            }
            if (_changed)
            {
                Save();
                _changed = false;
                if (!UiColorMath.Same(_now.Color, _colorBefore))
                {
                    BasisSettingsDefaults.UIColorRecent.SetValue(BasisUiColorRules.AddRecent(BasisSettingsDefaults.UIColorRecent.RawValue, _now.Color));
                }
            }
        }

        private void OnDestroy()
        {
            OnPanelReleased();
            Destroy(_squareTexture);
            Destroy(_hueTexture);
            Destroy(_opacityTexture);
        }
    }

    internal sealed class BasisColorPickerBeside : MonoBehaviour, IPointerClickHandler
    {
        public void OnPointerClick(PointerEventData eventData) => BasisColorPickerWindow.Close();
    }
}
