using System;
using Basis;
using Basis.BasisUI;
using Basis.BasisUI.Styling;
using Basis.Scripts.Drivers;
using Basis.Scripts.Networking;
using Basis.Scripts.Networking.NetworkedAvatar;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// The line beside the title of the settings window. A press on it opens <see cref="BasisReadoutWindow"/>, where the player
/// picks what it shows. It has its own text and canvas, so a new number never lays out the header or redraws the panel, and
/// it does not run at all while nothing is picked. The styles only repaint or lift the letters that are there.
/// </summary>
public class BasisFrameRateVisualization : MonoBehaviour
{
    private const float RedrawInterval = 0.1f;
    private const float PaintInterval = 1f / 30f;
    private const float TitleGap = 26f, Padding = 12f, Height = 56f, TextScale = 0.7f, SmallestText = 12f, QuietAlpha = 0.8f, HoverAlpha = 0.12f, WidthSlack = 6f;

    private TextMeshProUGUI _title, _label;
    private RectTransform _line;
    private Image _area;
    private BasisHeaderLine _text;
    private readonly BasisHeaderPaint _paint = new BasisHeaderPaint();
    private readonly Color32[] _gradeColors = new Color32[(int)BasisReadingGrade.Poor + 1];
    private BasisReadingGrades _grades;
    private BasisRateMinute _minute;
    private BasisReadout _shown;
    private BasisReadings _readings;
    private float _redrawTimer, _paintTimer, _nextTimeUpdate, _nextTargetUpdate, _targetRate, _styleSeconds, _speed;
    private bool _ticking, _quiet, _still;
    private Action<bool> _picked;
    private Action<string> _styled;
    private Action<float> _sped;
    private Action<TMP_TextInfo> _paintText;

    public static BasisFrameRateVisualization Attach(BasisMenuPanel panel)
    {
        TextMeshProUGUI title = panel != null ? panel.Descriptor.TitleLabel : null;
        if (title == null)
        {
            return null;
        }
        BasisFrameRateVisualization line = title.gameObject.AddComponent<BasisFrameRateVisualization>();
        line.Build(title, panel.Descriptor.Header);
        return line;
    }

    private void Build(TextMeshProUGUI title, RectTransform header)
    {
        _title = title;
        _text = new BasisHeaderLine(BasisLocalization.Get("settings.header.time"), BasisLocalization.Get("settings.readouts.sessionLabel"));

        // The title takes all the room up to the buttons, so its right edge is where this has to end.
        _line = BasisWorldPanelKit.CreateRect("Readouts", title.transform, Vector2.zero, Vector2.zero);
        _line.anchorMin = new Vector2(0f, 0.5f);
        _line.anchorMax = new Vector2(1f, 0.5f);
        _line.pivot = new Vector2(0f, 0.5f);
        float start = Mathf.Ceil(title.GetPreferredValues(title.text).x) + TitleGap;
        _line.offsetMin = new Vector2(start, -Height * 0.5f);
        _line.offsetMax = new Vector2(0f, Height * 0.5f);

        Canvas parent = title.GetComponentInParent<Canvas>();
        Canvas canvas = _line.gameObject.AddComponent<Canvas>();
        if (parent != null)
        {
            canvas.additionalShaderChannels = parent.additionalShaderChannels;
        }

        RectTransform area = BasisWorldPanelKit.CreateRect("Press Area", _line, Vector2.zero, new Vector2(Height, Height));
        area.anchorMin = area.anchorMax = area.pivot = new Vector2(0f, 0.5f);
        area.anchoredPosition = new Vector2(-Padding, 0f);
        _area = area.gameObject.AddComponent<Image>();
        Image menuImage = header != null ? header.GetComponentInChildren<Button>(true)?.targetGraphic as Image : null;
        if (menuImage != null)
        {
            _area.material = menuImage.material;
            _area.sprite = menuImage.sprite;
            _area.type = menuImage.type;
            _area.pixelsPerUnitMultiplier = menuImage.pixelsPerUnitMultiplier;
        }
        UiShape.Round(_area);
        area.gameObject.AddComponent<BasisReadoutPressArea>().Bind(_area, HoverAlpha);

        _label = BasisWorldPanelKit.CreateRect("Text", _line, Vector2.zero, Vector2.zero).gameObject.AddComponent<TextMeshProUGUI>();
        BasisWorldPanelKit.Stretch(_label.rectTransform);
        _label.raycastTarget = false;
        _label.alignment = TextAlignmentOptions.MidlineLeft;
        _label.textWrappingMode = TextWrappingModes.Normal;
        _label.overflowMode = TextOverflowModes.Ellipsis;
        _label.richText = false;
        _paintText = Paint;
        _label.OnPreRenderText += _paintText;
        TakeTitleStyle();

        Restart();
    }

    private void TakeTitleStyle()
    {
        _label.font = _title.font;
        _label.fontSharedMaterial = _title.fontSharedMaterial;
        _label.fontStyle = _title.fontStyle;
        _label.fontSizeMax = _title.fontSize * TextScale;
        _label.fontSizeMin = SmallestText;
        _label.enableAutoSizing = true;
        TakeStyle();
    }

    private void TakeStyle()
    {
        UiStylePalette palette = UiStyleSettings.GetActivePalette();
        BasisReadoutStyle style = BasisReadoutWindow.PickedStyle();
        _still = UiLook.ReducedMotion;
        _speed = BasisSettingsDefaults.ReadoutSpeed.RawValue;
        _paint.Set(style, _title.color);
        if (style == BasisReadoutStyle.TrafficLight)
        {
            _gradeColors[(int)BasisReadingGrade.None] = _title.color;
            _gradeColors[(int)BasisReadingGrade.Good] = BasisHeaderPaint.Readable(palette.SuccessColor);
            _gradeColors[(int)BasisReadingGrade.Fair] = BasisHeaderPaint.Readable(palette.CautionColor);
            _gradeColors[(int)BasisReadingGrade.Poor] = BasisHeaderPaint.Readable(palette.DangerColor);
        }
        PaintLabel();
    }

    private void PaintLabel()
    {
        Color color = _quiet ? _title.color : _paint.Letter;
        if (_quiet)
        {
            color.a *= QuietAlpha;
        }
        _label.color = color;
    }

    private void OnEnable()
    {
        _picked ??= _ => Restart();
        BasisSettingsBinding<bool>[] switches = BasisReadoutWindow.Switches;
        for (int Index = 0; Index < switches.Length; Index++)
        {
            switches[Index].OnChanged += _picked;
        }
        _styled ??= _ => Restyle();
        _sped ??= speed => _speed = speed;
        BasisSettingsDefaults.ReadoutStyle.OnChanged += _styled;
        BasisSettingsDefaults.ReadoutSpeed.OnChanged += _sped;
        UiStyleSettings.Updated += Restyle;
        UiLook.MotionChanged += Restyle;
        if (_label != null)
        {
            TakeStyle();
            Restart();
        }
    }

    private void OnDisable()
    {
        BasisSettingsBinding<bool>[] switches = BasisReadoutWindow.Switches;
        for (int Index = 0; Index < switches.Length; Index++)
        {
            switches[Index].OnChanged -= _picked;
        }
        BasisSettingsDefaults.ReadoutStyle.OnChanged -= _styled;
        BasisSettingsDefaults.ReadoutSpeed.OnChanged -= _sped;
        UiStyleSettings.Updated -= Restyle;
        UiLook.MotionChanged -= Restyle;
        SetTicking(false);
    }

    /// <summary>The header gives the title its width only after this was built, and again when a button comes or goes.</summary>
    private void OnRectTransformDimensionsChange()
    {
        if (_label != null)
        {
            _label.ForceMeshUpdate();
            FitArea();
        }
    }

    private void Restyle()
    {
        if (_label != null)
        {
            TakeTitleStyle();
            _nextTargetUpdate = 0f;
            Redraw(true);
        }
    }

    /// <summary>Takes over what is picked now and shows it at once.</summary>
    private void Restart()
    {
        _shown = BasisReadoutWindow.Picked();
        SetTicking(isActiveAndEnabled && (_shown & ~BasisReadout.ClockForm) != BasisReadout.None);
        bool wantsMinute = (_shown & BasisReadout.LowHigh) != 0;
        if (!wantsMinute)
        {
            _minute = null;
        }
        else if (_minute == null)
        {
            _minute = new BasisRateMinute();
        }
        _redrawTimer = 0f;
        _nextTimeUpdate = 0f;
        Redraw(false);
    }

    private void SetTicking(bool ticking)
    {
        if (_ticking == ticking)
        {
            return;
        }
        _ticking = ticking;
        if (ticking)
        {
            BasisFrameClock.AddRequest();
            BasisFrameClock.OnTick += OnFrameTick;
        }
        else
        {
            BasisFrameClock.OnTick -= OnFrameTick;
            BasisFrameClock.RemoveRequest();
        }
    }

    private void OnFrameTick()
    {
        float delta = Time.unscaledDeltaTime;
        _minute?.AddFrame(delta);
        bool moving = _paint.Moves && !_still && !_quiet;
        if (moving)
        {
            _paintTimer += delta;
            _styleSeconds += delta * _speed;
        }
        _redrawTimer += delta;
        if (_redrawTimer >= RedrawInterval)
        {
            // A long frame is not made up for.
            _redrawTimer = Mathf.Min(_redrawTimer - RedrawInterval, RedrawInterval);
            if (Redraw(false))
            {
                return;
            }
        }
        if (moving && _paintTimer >= PaintInterval)
        {
            Paint(_label.textInfo);
            _label.UpdateVertexData(_paint.Lifts ? TMP_VertexDataUpdateFlags.Vertices : TMP_VertexDataUpdateFlags.Colors32);
        }
    }

    /// <summary>
    /// Runs before the text gives a new mesh away, and for a moving style in between. It starts from the places the text
    /// itself worked out, so nothing adds up.
    /// </summary>
    private void Paint(TMP_TextInfo info)
    {
        _paintTimer = 0f;
        if (_quiet || !_paint.Paints)
        {
            return;
        }
        bool graded = _paint.Style == BasisReadoutStyle.TrafficLight, lifts = _paint.Lifts;
        if (lifts && _still)
        {
            return;
        }
        float second = _paint.Style == BasisReadoutStyle.Pulse && !_still ? DateTime.UtcNow.Millisecond * 0.001f : 0f;
        TMP_CharacterInfo[] letters = info.characterInfo;
        for (int Index = 0; Index < info.characterCount; Index++)
        {
            ref TMP_CharacterInfo letter = ref letters[Index];
            if (!letter.isVisible)
            {
                continue;
            }
            ref TMP_MeshInfo mesh = ref info.meshInfo[letter.materialReferenceIndex];
            int corner = letter.vertexIndex;
            if (lifts)
            {
                Vector3 lift = new Vector3(0f, _paint.LiftOf(Index, _styleSeconds), 0f);
                Vector3[] corners = mesh.vertices;
                corners[corner] = letter.vertex_BL.position + lift;
                corners[corner + 1] = letter.vertex_TL.position + lift;
                corners[corner + 2] = letter.vertex_TR.position + lift;
                corners[corner + 3] = letter.vertex_BR.position + lift;
                continue;
            }
            Color32 color = graded ? _gradeColors[(int)_grades.Of(_text.ItemAt(letter.index))] : _paint.ColorOf(Index, _styleSeconds, second);
            Color32[] colors = mesh.colors32;
            colors[corner] = colors[corner + 1] = colors[corner + 2] = colors[corner + 3] = color;
        }
    }

    /// <summary>True when the text made a new mesh.</summary>
    private bool Redraw(bool restyled)
    {
        Read();
        bool changed = _text.Write(_shown, _readings) || restyled, quiet = _text.Length == 0;
        if (_paint.Style == BasisReadoutStyle.TrafficLight)
        {
            changed |= Grade();
        }
        if (quiet != _quiet)
        {
            _quiet = quiet;
            PaintLabel();
        }
        else if (!changed)
        {
            return false;
        }

        if (quiet)
        {
            _label.SetText(BasisLocalization.Get(BasisReadoutWindow.TitleKey));
        }
        else
        {
            _label.SetCharArray(_text.Text, 0, _text.Length);
        }
        _label.ForceMeshUpdate();
        FitArea();
        return true;
    }

    private bool Grade()
    {
        float time = Time.unscaledTime;
        if (time >= _nextTargetUpdate)
        {
            _nextTargetUpdate = time + 1f;
            double target = BasisFrameBottleneck.ResolveTargetMs();
            _targetRate = target > 0.0 ? (float)(1000.0 / target) : 0f;
        }
        return _grades.Update(_readings, _targetRate, time);
    }

    private void Read()
    {
        if ((_shown & (BasisReadout.Time | BasisReadout.Session)) != 0)
        {
            float time = Time.unscaledTime;
            if (time >= _nextTimeUpdate)
            {
                DateTime now = DateTime.Now;
                _readings.Hour = now.Hour;
                _readings.Minute = now.Minute;
                _readings.Second = now.Second;
                _nextTimeUpdate = time + 1f - now.Millisecond * 0.001f;
                BasisNetworkPlayer player = BasisNetworkConnection.LocalPlayerPeer != null ? BasisNetworkPlayer.LocalPlayer : null;
                _readings.SessionSeconds = (int)(Time.realtimeSinceStartupAsDouble - (player != null ? player.JoinTime : 0.0));
            }
        }
        if ((_shown & BasisReadout.NeedsServer) != 0)
        {
            var peer = BasisNetworkConnection.LocalPlayerPeer;
            _readings.Connected = peer != null;
            if (peer != null)
            {
                _readings.RoundTrip = peer.RoundTripTime;
                _readings.OneWay = peer.Ping;
                _readings.Players = BasisNetworkPlayers.ReceiverCount + 1;
                _readings.PlayerLimit = BasisNetworkManagement.ServerMetaDataMessage.PeerLimit;
            }
        }
        _readings.FrameRate = BasisFrameClock.SmoothedFramesPerSecond;
        if (_minute != null)
        {
            _readings.LowestRate = _minute.Lowest;
            _readings.HighestRate = _minute.Highest;
        }
    }

    /// <summary>The place to press is as wide as the text and no wider.</summary>
    private void FitArea()
    {
        float width = Mathf.Min(_label.textBounds.max.x - _label.rectTransform.rect.xMin, _line.rect.width) + Padding * 2f;
        Vector2 size = _area.rectTransform.sizeDelta;
        if (width > size.x || width < size.x - WidthSlack * 2f)
        {
            _area.rectTransform.sizeDelta = new Vector2(width + WidthSlack, Height);
        }
    }
}

/// <summary>Takes the pointer for the line: hover text and highlight, and the press that opens the window.</summary>
public sealed class BasisReadoutPressArea : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    private Image _image;
    private float _hoverAlpha;
    private bool _pointerInside;

    public void Bind(Image image, float hoverAlpha)
    {
        _image = image;
        _hoverAlpha = hoverAlpha;
        Light(false);
    }

    private void Light(bool on)
    {
        _image.color = new Color(1f, 1f, 1f, on ? _hoverAlpha : 0f);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        _pointerInside = true;
        Light(true);
        BasisMainMenu.ShowTooltip(BasisLocalization.Get(BasisReadoutWindow.OpenTooltipKey), _image.rectTransform);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        Leave();
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        Leave();
        BasisReadoutWindow.Open();
    }

    private void OnDisable()
    {
        Leave();
    }

    private void Leave()
    {
        if (!_pointerInside)
        {
            return;
        }
        _pointerInside = false;
        Light(false);
        BasisMainMenu.HideTooltip();
    }
}
