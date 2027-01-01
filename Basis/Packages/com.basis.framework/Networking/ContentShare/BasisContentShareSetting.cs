using Unity.Scripting.LifecycleManagement;
using Basis.BasisUI;
using Basis.Scripts.Networking;
using System;
using System.Collections.Generic;
using UnityEngine;
using static SerializableBasis;

[AutoStaticsCleanup]
public static partial class BasisContentShareSetting
{
    private static readonly Color SettingColor = new Color(0.62f, 0.64f, 1f, 1f);
    private const string PathSeparator = " › ";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    public static void Register()
    {
        BasisContentSharePayloadRegistry.Register(new BasisContentSharePayloadKind
        {
            Type = ContentShareType.Setting,
            Name = "Setting",
            NameKey = "content.share.type.setting",
            Color = SettingColor,
            ShareableKind = BasisShareableKind.Setting,
            Describe = Describe,
        });
    }

    public static void AddShareOption(PanelComponent control, BasisMenuDialoguePanel dialogue)
    {
        if (dialogue == null || BasisNetworkConnection.LocalPlayerPeer == null) return;
        if (!TryCapture(control, out ContentShareSetting.Contents location, out ContentShareSetting.Contents value)) return;
        dialogue.AddOption(BasisLocalization.Get("library.share"), () =>
        {
            Dismiss(dialogue);
            Offer(control, location, value);
        }, false);
    }

    public static bool CanOffer(PanelComponent control) =>
        BasisNetworkConnection.LocalPlayerPeer != null && control != null && control.CanShareSetting && BasisMenuLocation.IsOnOpenPanel(control);

    public static void OfferShare(PanelComponent control)
    {
        if (BasisNetworkConnection.LocalPlayerPeer == null) return;
        if (!TryCapture(control, out ContentShareSetting.Contents location, out ContentShareSetting.Contents value)) return;
        Offer(control, location, value);
    }

    /// <summary>
    /// Every setting in a section with its value. Names of devices, players and files stay out: a chosen text goes only when it is
    /// one of the menu's own, a colour, or a plain size or count.
    /// </summary>
    public static ContentShareSetting.Contents CaptureSection(PanelSectionToggle section, ContentShareSetting.Contents location, List<BasisMenuDialoguePanel.DetailRow> rows)
    {
        List<ContentShareSetting.Item> items = new List<ContentShareSetting.Item>();
        List<PanelComponent> controls = section.ControlsWithin();
        for (int Index = 0; Index < controls.Count && items.Count < ContentShareSetting.MaxItems; Index++)
        {
            PanelComponent control = controls[Index];
            if (!control.CanShareSetting || !control.TryGetShareValue(out string type, out string value, out string display)) continue;
            if (type == ContentShareSetting.TextType && !IsTextOfTheMenu(display) && !IsPlainSize(display) && !IsPlainColor(display)) continue;
            string key = BasisMenuLocation.ControlKey(control);
            if (!BasisMenuLocation.IsKeyOfTheMenu(key) || !ContentShareSetting.IsValidKey(key) || !ContentShareSetting.IsValidValue(type, value)) continue;
            items.Add(new ContentShareSetting.Item { Key = key, ValueType = type, Value = value });
            rows?.Add(new BasisMenuDialoguePanel.DetailRow(BasisMenuLocation.TitleOf(control), BasisContentShareText.Verbatim(display ?? value), true));
        }
        if (items.Count == 0) return null;
        return new ContentShareSetting.Contents { Menu = location.Menu, Tab = location.Tab, Key = location.Key, Title = location.Title, Path = location.Path, Items = items };
    }

    private static bool IsTextOfTheMenu(string display) => !string.IsNullOrEmpty(display) && BasisLocalization.TryFindKey(display, out _);

    private static bool IsPlainColor(string display) => !string.IsNullOrEmpty(display) && display[0] == '#' && Basis.BasisUI.Styling.UiColorMath.TryParse(display, out _);

    private static bool IsPlainSize(string display)
    {
        if (string.IsNullOrEmpty(display) || display[0] < '0' || display[0] > '9') return false;
        for (int Index = 0; Index < display.Length; Index++)
        {
            char c = display[Index];
            if (!((c >= '0' && c <= '9') || c == ' ' || c == 'x' || c == '\u00D7' || c == '.' || c == ':' || c == 'p')) return false;
        }
        return true;
    }

    public static bool TryCapture(PanelComponent control, out ContentShareSetting.Contents location, out ContentShareSetting.Contents value)
    {
        location = null;
        value = null;
        if (control == null || !control.CanShareSetting || !BasisMenuLocation.TryLocate(control, out string menu, out string tab, out string path)) return false;
        string key = BasisMenuLocation.ControlKey(control);
        if (!ContentShareSetting.IsValidMenu(menu) || !ContentShareSetting.IsValidKey(tab) || !ContentShareSetting.IsValidKey(key)) return false;

        string title = BasisMenuLocation.TitleOf(control);
        if (string.IsNullOrEmpty(title)) title = key;
        location = new ContentShareSetting.Contents { Menu = menu, Tab = tab, Key = key, Title = title, Path = path };
        if (control.TryGetShareValue(out string type, out string text, out string display))
        {
            value = new ContentShareSetting.Contents { Menu = menu, Tab = tab, Key = key, Title = title, Path = path, ValueType = type, Value = text, ValueText = display };
        }
        return true;
    }

    public static Predicate<PanelComponent> Matcher(ContentShareSetting.Contents setting)
    {
        Predicate<PanelComponent> identity = setting != null ? BasisMenuLocation.Matcher(setting.Key) : null;
        if (identity == null) return null;
        return control => control != null && identity(control) && control.CanShareSetting;
    }

    public static string DisplayTitle(ContentShareSetting.Contents setting) => string.IsNullOrEmpty(setting.Title) ? setting.Key : setting.Title;

    public static string Label(ContentShareSetting.Contents setting)
    {
        string title = DisplayTitle(setting);
        return setting.HasValue && !string.IsNullOrEmpty(setting.ValueText) ? $"{title}: {setting.ValueText}" : title;
    }

    public static void Show(ContentShareSetting.Contents setting)
    {
        if (setting == null) return;
        BasisMovedSettings.Follow(setting);
        BasisMenuLocation.Reveal(setting.Menu, setting.Tab, Matcher(setting), (control, path) =>
        {
            if (setting.HasItems) OfferSection(control, path, setting);
            else if (setting.HasValue) OfferValue(control, path, setting);
        }, () => ShowMissing(setting));
    }

    internal static void Present(BasisContentSphere sphere, string title, string sharerLine)
    {
        string sphereId = sphere.SphereNetID;
        bool canRemove = sphere.CanLocalPlayerRemove;
        bool readable = ContentShareSetting.TryRead(sphere.ContentURL, out ContentShareSetting.Contents setting);

        BasisMainMenu.Open();
        BasisMenuBase<BasisMainMenu> menu = BasisMainMenu.Instance;
        if (menu == null || menu.Dialogue != null) return;

        string question = BasisLocalization.Get(!readable ? "content.share.setting.unreadable" : setting.HasItems ? "content.share.section.question" : setting.HasValue ? "content.share.setting.value.question" : "content.share.setting.location.question");
        string description = string.IsNullOrEmpty(sharerLine) ? question : $"{sharerLine}\n\n{question}";
        if (readable)
        {
            menu.OpenDialogue(title, description, BasisLocalization.Get("content.share.setting.show"), BasisLocalization.Get("ui.cancel"), accepted =>
            {
                if (accepted) Show(setting);
            }, category: BasisNotificationCategory.Content);
        }
        else
        {
            menu.OpenDialogue(title, description, BasisLocalization.Get("ui.ok"), _ => { }, category: BasisNotificationCategory.Content);
        }
        BasisMenuDialoguePanel dialogue = menu.Dialogue;
        if (dialogue == null) return;
        dialogue.CaptureOnClose = false;
        if (readable) dialogue.ShowDetails(DetailRows(setting));
        if (canRemove) dialogue.EnableAlternate(BasisLocalization.Get("library.delete"), () => BasisContentShareManager.RequestRemoveSphere(sphereId));
        if (readable && canRemove && dialogue.AcceptButton != null && dialogue.DeclineButton != null)
        {
            dialogue.DeclineButton.rectTransform.SetSiblingIndex(dialogue.AcceptButton.rectTransform.GetSiblingIndex() + 1);
        }
    }

    private static void Offer(PanelComponent control, ContentShareSetting.Contents location, ContentShareSetting.Contents value)
    {
        if (control is PanelSectionToggle section)
        {
            List<BasisMenuDialoguePanel.DetailRow> contents = new List<BasisMenuDialoguePanel.DetailRow>();
            ContentShareSetting.Contents whole = CaptureSection(section, location, contents);
            if (whole != null)
            {
                OfferWhole(location, whole, contents);
                return;
            }
        }
        string body = BasisLocalization.Get("content.share.setting.offer.body", Quoted(DisplayTitle(location)));
        BasisMenuDialoguePanel dialogue = OpenPrompt(BasisLocalization.Get("content.share.setting.offer.title"), body, BasisLocalization.Get("content.share.setting.location"), BasisLocalization.Get("ui.cancel"), accepted =>
        {
            if (accepted) Share(location);
        });
        if (dialogue == null) return;

        List<BasisMenuDialoguePanel.DetailRow> rows = new List<BasisMenuDialoguePanel.DetailRow>(2) { Row("content.share.setting.where", Where(location)) };
        if (value != null)
        {
            rows.Add(Row("content.share.setting.yourValue", value.ValueText));
            dialogue.EnableAlternate(BasisLocalization.Get("content.share.setting.value"), () => Share(value));
        }
        dialogue.ShowDetails(rows);
    }

    private static void OfferWhole(ContentShareSetting.Contents location, ContentShareSetting.Contents whole, List<BasisMenuDialoguePanel.DetailRow> contents)
    {
        // Shown is what fits into one share, which is what the others get.
        if (ContentShareSetting.TryRead(ContentShareSetting.Write(whole), out ContentShareSetting.Contents sent) && sent.HasItems && sent.Items.Count < contents.Count)
        {
            contents.RemoveRange(sent.Items.Count, contents.Count - sent.Items.Count);
        }
        BasisMenuDialoguePanel dialogue = OpenPrompt(BasisLocalization.Get("content.share.setting.offer.title"), BasisLocalization.Get("content.share.section.offer.body", Quoted(DisplayTitle(location))), BasisLocalization.Get("content.share.section.all"), BasisLocalization.Get("ui.cancel"), accepted =>
        {
            if (accepted) Share(whole);
        });
        if (dialogue == null) return;
        dialogue.EnableAlternate(BasisLocalization.Get("content.share.setting.location"), () => Share(location));
        dialogue.ShowDetails(contents);
    }

    /// <summary>Lists what the shared values would change here, and sets all of it on one press.</summary>
    private static void OfferSection(PanelComponent control, string path, ContentShareSetting.Contents setting)
    {
        if (!(control is PanelSectionToggle section)) return;
        List<BasisMenuDialoguePanel.DetailRow> rows = new List<BasisMenuDialoguePanel.DetailRow>();
        List<PanelComponent> controls = section.ControlsWithin();
        int unusable = 0;
        for (int Index = 0; Index < setting.Items.Count; Index++)
        {
            ContentShareSetting.Item item = setting.Items[Index];
            PanelComponent target = Find(controls, item.Key);
            if (target == null || !target.TryReadShareValue(item.ValueType, item.Value, out string shared, out string current, out bool unchanged))
            {
                unusable++;
            }
            else if (!unchanged)
            {
                rows.Add(new BasisMenuDialoguePanel.DetailRow(BasisMenuLocation.TitleOf(target), BasisContentShareText.Verbatim(string.Format(BasisLocalization.Get("menu.panel.reset.changed.entry"), current, shared)), true));
            }
        }

        string title = BasisMenuLocation.TitleOf(control);
        if (string.IsNullOrEmpty(title)) title = DisplayTitle(setting);
        string left = unusable > 0 ? "\n" + BasisLocalization.Get("content.share.section.skipped", unusable) : string.Empty;
        if (rows.Count == 0)
        {
            string nothing = unusable == setting.Items.Count ? BasisLocalization.Get("content.share.setting.value.unusable") : BasisLocalization.Get("content.share.section.same") + left;
            OpenPrompt(title, nothing, BasisLocalization.Get("ui.ok"), null, _ => { });
            return;
        }
        BasisMenuDialoguePanel dialogue = OpenPrompt(title, BasisLocalization.Get("content.share.section.apply.body") + left, BasisLocalization.Get("content.share.setting.apply"), BasisLocalization.Get("ui.cancel"), accepted =>
        {
            if (accepted) ApplySection(section, setting.Items);
        });
        dialogue?.ShowDetails(rows);
    }

    /// <summary>Twice over the list: a switch further down may unlock or bring in a row above it.</summary>
    private static void ApplySection(PanelSectionToggle section, List<ContentShareSetting.Item> items)
    {
        for (int Pass = 0; Pass < 2; Pass++)
        {
            for (int Index = 0; Index < items.Count; Index++)
            {
                if (section == null) return;
                ContentShareSetting.Item item = items[Index];
                // Looked up every time, as a value may have made the rows anew.
                PanelComponent target = Find(section.ControlsWithin(), item.Key);
                if (target == null || !target.IsInteractable || !target.TryReadShareValue(item.ValueType, item.Value, out _, out _, out bool unchanged) || unchanged) continue;
                target.TryApplyShareValue(item.ValueType, item.Value);
            }
        }
    }

    private static PanelComponent Find(List<PanelComponent> controls, string key)
    {
        Predicate<PanelComponent> match = BasisMenuLocation.Matcher(key);
        for (int Index = 0; match != null && Index < controls.Count; Index++)
        {
            if (match(controls[Index]) && controls[Index].CanShareSetting) return controls[Index];
        }
        return null;
    }

    private static void Share(ContentShareSetting.Contents setting)
    {
        if (BasisNetworkConnection.LocalPlayerPeer == null)
        {
            BasisDebug.LogWarning("Setting was not shared: not connected to a server.", BasisDebug.LogTag.Networking);
            return;
        }
        BasisContentShareManager.ShareInlinePayload(ContentShareSetting.Write(setting), ContentShareType.Setting);
    }

    private static void OfferValue(PanelComponent control, string path, ContentShareSetting.Contents setting)
    {
        string title = BasisMenuLocation.TitleOf(control);
        if (string.IsNullOrEmpty(title)) title = DisplayTitle(setting);
        if (!control.TryReadShareValue(setting.ValueType, setting.Value, out string shared, out string current, out bool unchanged))
        {
            OpenPrompt(title, BasisLocalization.Get("content.share.setting.value.unusable"), BasisLocalization.Get("ui.ok"), null, _ => { });
            return;
        }
        if (unchanged)
        {
            OpenPrompt(title, BasisLocalization.Get("content.share.setting.value.same"), BasisLocalization.Get("ui.ok"), null, _ => { })?.ShowDetails(new[] { Row("content.share.setting.yourValue", current) });
            return;
        }
        if (!control.IsInteractable)
        {
            OpenPrompt(title, BasisLocalization.Get("content.share.setting.value.locked"), BasisLocalization.Get("ui.ok"), null, _ => { });
            return;
        }

        string key = setting.Key;
        string valueType = setting.ValueType;
        string value = setting.Value;
        BasisMenuDialoguePanel dialogue = OpenPrompt(title, BasisLocalization.Get("content.share.setting.apply.body"), BasisLocalization.Get("content.share.setting.apply"), BasisLocalization.Get("ui.cancel"), accepted =>
        {
            if (!accepted) return;
            if (control == null || !control.TryApplyShareValue(valueType, value))
            {
                BasisDebug.LogWarning($"Shared value for setting '{key}' could not be applied.", BasisDebug.LogTag.Networking);
            }
        });
        dialogue?.ShowDetails(new[]
        {
            Row("content.share.setting.where", path),
            Row("content.share.setting.yourValue", current),
            Row("content.share.setting.sharedValue", shared),
        });
    }

    private static void ShowMissing(ContentShareSetting.Contents setting)
    {
        OpenPrompt(BasisLocalization.Get("content.share.setting.missing.title"), BasisLocalization.Get("content.share.setting.missing", Quoted(DisplayTitle(setting))), BasisLocalization.Get("ui.ok"), null, _ => { });
    }

    private static BasisMenuDialoguePanel OpenPrompt(string title, string body, string accept, string decline, Action<bool> callback)
    {
        BasisMenuBase<BasisMainMenu> menu = BasisMainMenu.Instance;
        if (menu == null || (menu.Dialogue != null && !menu.Dialogue.IsReleased)) return null;
        BasisMenuDialoguePanel dialogue = BasisMenuDialoguePanel.CreateNew(title, body, accept, decline, callback, false, BasisPanelSeverity.None, BasisNotificationCategory.Content);
        if (dialogue == null) return null;
        menu.Dialogue = dialogue;
        dialogue.CaptureOnClose = false;
        return dialogue;
    }

    private static void Dismiss(BasisMenuDialoguePanel dialogue)
    {
        if (dialogue == null || dialogue.IsReleased) return;
        dialogue.CaptureOnClose = false;
        dialogue.ReleaseInstance();
    }

    private static string Describe(string payload) => ContentShareSetting.TryRead(payload, out ContentShareSetting.Contents setting) ? Label(setting) : null;

    private static string Where(ContentShareSetting.Contents setting) => string.IsNullOrEmpty(setting.Path) ? DisplayTitle(setting) : setting.Path + PathSeparator + DisplayTitle(setting);

    private static string Quoted(string text) => $"\"{BasisContentShareText.Plain(text)}\"";

    private static BasisMenuDialoguePanel.DetailRow Row(string key, string value) =>
        new BasisMenuDialoguePanel.DetailRow(BasisLocalization.Get(key), BasisContentShareText.Verbatim(value ?? string.Empty), true);

    private static List<BasisMenuDialoguePanel.DetailRow> DetailRows(ContentShareSetting.Contents setting)
    {
        List<BasisMenuDialoguePanel.DetailRow> rows = new List<BasisMenuDialoguePanel.DetailRow>(3) { Row("content.share.type.setting", DisplayTitle(setting)) };
        if (!string.IsNullOrEmpty(setting.Path)) rows.Add(Row("content.share.setting.where", setting.Path));
        if (setting.HasItems) rows.Add(Row("content.share.section.count", setting.Items.Count.ToString()));
        if (setting.HasValue) rows.Add(Row("content.share.setting.theirValue", string.IsNullOrEmpty(setting.ValueText) ? setting.Value : setting.ValueText));
        return rows;
    }
}
