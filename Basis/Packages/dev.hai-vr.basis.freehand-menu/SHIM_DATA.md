# Freehand Menu Shim: public API

```csharp
using System;
using System.Collections.Generic;
using UnityEngine;

namespace HVR.Freehand
{
    [Flags]
    public enum FreehandItemFlags
    {
        None = 0,
        Submenu = 1,
        Unclickable = 2,
        Centered = 4,
        ValueIsCaption = 8,
        Hidden = 16,
        HiddenButTakesSpace = 32,
        LeftHandOnly = 64,
        RightHandOnly = 128,
        NonHandOnly = 256,
        CloseMenuOnRelease = 8192,
        IconLeftSide = 16384,
        IconRightSide = 32768
    }

    [Flags]
    public enum FreehandMenuFlags
    {
        None = 0,
        Reserved0 = 1
    }

    public enum FreehandPositionHint
    {
        Default = 0,
        Up = 1
    }

    public enum FreehandLayout
    {
        Vertical = 0,
        Settings = 1,
        Horizontal = 2,
        RadialClockwise = 3,
        Cardinal = 4,
        RadialUpDown = 5,
        CenterAndSides = 6
    }

    public enum FreehandHand
    {
        LeftHand = 0,
        RightHand = 1,
        NonHand = 2
    }

    public enum FreehandInteractionEventType
    {
        Press = 0,
        Release = 1,
        HoverStart = 2,
        HoverEnd = 3,
        ValueChanged = 4,
        ValueDragged = 5,
        DragBegan = 6,
        DragEnded = 7
    }

    public struct FreehandInteractionEvent
    {
        public string Id;
        public FreehandHand Hand;
        public FreehandInteractionEventType EventType;
        public float Value; // ValueChanged and ValueDragged
    }

    public enum FreehandItemList
    {
        Default = 0,
        Up = 1,
        Down = 2,
        Left = 3,
        Right = 4
    }

    public struct FreehandIconRef
    {
        public bool IsSet { get; }
        public static FreehandIconRef FromName(string materialIconName);
        public static FreehandIconRef FromCodePoint(int codePoint);
    }

    public enum FreehandSliderApplyMode
    {
        OnRelease = 0,
        WhileDragging = 1
    }

    public class FreehandSlider
    {
        public float Min;
        public float Max = 1f;
        public float Value;
        public FreehandSliderApplyMode ApplyMode;

        public event Action<FreehandInteractionEvent> OnValueChanged; // Optional
        public event Action<FreehandInteractionEvent> OnValueDragged; // Optional
        public event Action<FreehandInteractionEvent> OnDragBegan; // Optional
        public event Action<FreehandInteractionEvent> OnDragEnded; // Optional

        public FreehandSlider();
        public FreehandSlider(float min, float max, float value);
    }

    public class FreehandItem
    {
        public string Id;
        public string LocalizationKey; // Optional
        public string LabelRaw = ""; // Optional
        public string ValueRaw = ""; // Optional
        public string ValueKey = ""; // Optional
        public FreehandItemFlags Flags; // Optional
        public FreehandItemList List; // Optional
        public FreehandIconRef Icon; // Optional
        public string CustomIcon = ""; // Optional
        public FreehandMenu Submenu; // Optional
        public FreehandSlider Slider; // Optional

        public event Action<FreehandInteractionEvent> OnPress; // Optional
        public event Action<FreehandInteractionEvent> OnRelease; // Optional
        public event Action<FreehandInteractionEvent> OnHoverStart; // Optional
        public event Action<FreehandInteractionEvent> OnHoverEnd; // Optional

        public FreehandItem(string id, string localizationKey = null);
        public FreehandItem(string id, Action<FreehandInteractionEvent> onPress);
        public FreehandItem(string id, string localizationKey, Action<FreehandInteractionEvent> onPress);
    }

    public class FreehandMenu
    {
        public FreehandLayout Layout; // Optional
        public FreehandPositionHint PositionHint = FreehandPositionHint.Default; // Optional
        public FreehandMenuFlags Flags; // Optional
        public List<FreehandItem> Items = new List<FreehandItem>(); // Optional
    }

    public class FreehandRootMenu
    {
        public string PropUuid;
        public string Id;
        public string LocalizationKey;
        public FreehandMenu Menu;
        public bool HasThemeColor; // Optional
        public Color ThemeColor; // Optional, used when HasThemeColor
        public Transform Anchor; // Optional

        public FreehandRootMenu(string propUuid, string id, string localizationKey, FreehandMenu menu);
    }

    public class BasisFreehandMenuShim
    {
        public BasisFreehandMenuShim(MonoBehaviour owner);

        public void SetFallbackLanguage(string lang);
        public void AddLocalization(string lang, Dictionary<string, string> texts);
        public bool AddLocalization(string lang, string json);
        public bool AddLocalization(string lang, TextAsset jsonAsset);
        public bool AddLocalizations(string jsonKeyedByLang);
        public bool AddLocalizations(TextAsset jsonAssetKeyedByLang);

        public bool AddRoot(FreehandRootMenu menu);

        public void SetLabelKey(string menuId, string itemId, string localizationKey);
        public void SetValueKey(string menuId, string itemId, string localizationKey);
        public void SetLabelRaw(string menuId, string itemId, string text);
        public void SetValueRaw(string menuId, string itemId, string text);
        public void SetFlags(string menuId, string itemId, FreehandItemFlags flags, FreehandItemList list = FreehandItemList.Default);
        public void SetIcon(string menuId, string itemId, FreehandIconRef icon);
        public void SetCustomIcon(string menuId, string itemId, string name);
        public void ClearIcons(string menuId, string itemId);
        public void SetSliderValue(string menuId, string itemId, float value);

        public void PumpEvents();

        public event Action<string> OnIconRequested;   // raised by PumpEvents, once per name
        public void SendIconTexture(string name, Texture texture);
        public void SkipIcon(string name);

        public void Stop();
    }
}
```
