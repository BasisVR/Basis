using System;
using Basis;
using Basis.BasisUI;
using Basis.BasisUI.Styling;
using Basis.Scripts.Drivers;
using Basis.Scripts.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// The line beside the title of the settings window. A press on it opens <see cref="BasisReadoutWindow"/>, where the player
/// picks what it shows. It has its own text and canvas, so a new number never lays out the header or redraws the panel, and
/// it does not run at all while nothing is picked.
/// </summary>
public class BasisFrameRateVisualization : MonoBehaviour
{
    private const float RedrawInterval = 0.1f;
    private const float TitleGap = 26f, Padding = 12f, Height = 56f, TextScale = 0.7f, SmallestText = 12f, QuietAlpha = 0.65f, HoverAlpha = 0.12f, WidthSlack = 6f;

    private TextMeshProUGUI _title, _label;
    private RectTransform _line;
    private Image _area;
    private BasisHeaderLine _text;
    private BasisReadout _shown;
    private BasisReadings _readings;
    private float _redrawTimer, _nextTimeUpdate;
    private bool _ticking, _quiet;
    private Action<bool> _picked;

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
        _text = new BasisHeaderLine(BasisLocalization.Get("settings.header.time"));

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
        PaintLabel();
    }

    private void PaintLabel()
    {
        Color color = _title.color;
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
        UiStyleSettings.Updated += Restyle;
        if (_label != null)
        {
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
        UiStyleSettings.Updated -= Restyle;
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
        }
    }

    /// <summary>Takes over what is picked now and shows it at once.</summary>
    private void Restart()
    {
        _shown = BasisReadoutWindow.Picked();
        SetTicking(isActiveAndEnabled && _shown != BasisReadout.None);
        _redrawTimer = 0f;
        _nextTimeUpdate = 0f;
        Redraw();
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
        _redrawTimer += Time.unscaledDeltaTime;
        if (_redrawTimer < RedrawInterval)
        {
            return;
        }
        // A long frame is not made up for.
        _redrawTimer = Mathf.Min(_redrawTimer - RedrawInterval, RedrawInterval);
        Redraw();
    }

    private void Redraw()
    {
        Read();
        bool changed = _text.Write(_shown, _readings), quiet = _text.Length == 0;
        if (quiet != _quiet)
        {
            _quiet = quiet;
            PaintLabel();
        }
        else if (!changed)
        {
            return;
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
    }

    private void Read()
    {
        if ((_shown & BasisReadout.Time) != 0)
        {
            float time = Time.unscaledTime;
            if (time >= _nextTimeUpdate)
            {
                DateTime now = DateTime.Now;
                _readings.Hour = now.Hour;
                _readings.Minute = now.Minute;
                _readings.Second = now.Second;
                _nextTimeUpdate = time + 1f - now.Millisecond * 0.001f;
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
