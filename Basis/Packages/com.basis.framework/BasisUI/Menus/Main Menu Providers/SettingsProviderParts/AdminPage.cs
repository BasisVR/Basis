using Basis.Network.Core;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Networking;
using Basis.Scripts.Networking.NetworkedAvatar;
using BasisPermissions;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Basis.BasisUI
{
    /// <summary>
    /// The rows of the Admin page. Switches act at once; every other value waits in <see cref="AdminConfiguration.Changes"/>
    /// until the bar at the bottom sends it, so rows only show what is there and never hold a value themselves.
    /// </summary>
    internal sealed partial class AdminPage : MonoBehaviour
    {
        private const string K = "settings.admin.";
        private const string View = PermNodes.PermissionsView, Edit = PermNodes.PermissionsEdit;
        private const string Config = PermNodes.ConfigurationEditor, Lock = PermNodes.ModerationGlobalLock, Voice = PermNodes.ModerationOpusBitrate;

        private static AdminPendingChanges Changes => AdminConfiguration.Changes;
        private static string Get(string key) => BasisLocalization.Get(key);
        private static bool Has(string node) => BasisNetworkModeration.LocalPlayerHasNode(node);

        // ---- What is on the page ----

        /// <summary>Something only holders of a permission see, some of it only in some states.</summary>
        private sealed class Gate
        {
            public GameObject Object;
            public string Node;
            public Func<bool> When;
        }

        private sealed class Section
        {
            public string Name;
            public PanelSectionToggle Header;
            public PanelElementDescriptor Box;
            public Func<bool> Allowed;
            public TextMeshProUGUI State;
            public Func<string> StateText;
        }

        private sealed class Row
        {
            public AdminField Field;
            public PanelElementDescriptor Descriptor;
            public BasisPanelTint.Handle Tint;
            public string Resting;
            public bool Marked;
            public Action<string> Show;
            /// <summary>True while somebody is typing here, or what is typed cannot be used.</summary>
            public Func<bool> Busy;
            public Action Undone;
        }

        private readonly List<Gate> _gates = new();
        private readonly List<Section> _sections = new();
        private readonly List<Row> _rows = new();
        private readonly List<Action> _refreshes = new();
        private PanelTabPage _tab;
        private RectTransform _content;
        private CanvasGroup _group;
        private PanelRefreshOnShow _refresher;
        private bool _everything;

        /// <summary>Whether the page is what the player looks at, and not only kept ready for the search.</summary>
        public bool IsShown => isActiveAndEnabled && (_group != null || TryGetComponent(out _group) ? _group.interactable : true);

        public void Build(PanelTabPage tab)
        {
            _tab = tab;
            _content = tab.Descriptor.ContentParent;
            _refresher = new GameObject("Refresh", typeof(RectTransform)).AddComponent<PanelRefreshOnShow>();
            _refresher.transform.SetParent(transform, false);
            _refresher.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            _refresher.OnRefresh = Refresh;

            BuildServer();
            BuildLocks();
            BuildLimits();
            BuildMovement();
            BuildLibrary();
            BuildPermissions();
            BuildAdvanced();
            BuildBar();
            ApplyAccess();

            Changes.Changed += MarkStale;
            BasisNetworkManagement.OnlocalPermissionsChanged += OnAccessChanged;
            BasisNetworkModeration.OnAllowlistChanged += MarkStale;
            BasisNetworkModeration.OnPermissionsReceived += OnPermissionsReceived;
            BasisNetworkPlayer.OnPlayerJoined += OnRosterChanged;
            BasisNetworkPlayer.OnPlayerLeft += OnRosterChanged;
        }

        private void OnDestroy()
        {
            Changes.Changed -= MarkStale;
            BasisNetworkManagement.OnlocalPermissionsChanged -= OnAccessChanged;
            BasisNetworkModeration.OnAllowlistChanged -= MarkStale;
            BasisNetworkModeration.OnPermissionsReceived -= OnPermissionsReceived;
            BasisNetworkPlayer.OnPlayerJoined -= OnRosterChanged;
            BasisNetworkPlayer.OnPlayerLeft -= OnRosterChanged;
        }

        private void OnEnable()
        {
            // Admin panel open: every popup that may go to the notification list does.
            BasisNotificationCenter.BeginForcedScope();
            AdminConfiguration.PageOpened(this);
            if (SettingsProvider.BuildingForSearch)
            {
                return;
            }
            if (Has(PermNodes.ModerationAllowlist))
            {
                BasisNetworkModeration.RequestAllowlist();
            }
            if (Has(Config))
            {
                _ = AdminConfiguration.ReadServerInfo();
            }
            if (Has(View))
            {
                BasisNetworkModeration.RequestPermissions();
            }
            MarkStale();
            if (AdminConfiguration.ReturnToPlace)
            {
                ReturnToPlace();
            }
        }

        private void OnDisable()
        {
            BasisNotificationCenter.EndForcedScope();
            AdminConfiguration.PageLeft(this);
        }

        private void MarkStale()
        {
            if (_refresher != null)
            {
                _refresher.enabled = true;
            }
        }

        private void OnRosterChanged(BasisNetworkPlayer _) => BasisDeviceManagement.EnqueueOnMainThread(MarkStale);

        private void OnPermissionsReceived(BasisNetworkModeration.PermissionSnapshot _) => MarkStale();

        private void OnAccessChanged()
        {
            ApplyAccess();
            MarkStale();
        }

        // ---- The place somebody left the page at ----

        private static readonly HashSet<string> s_open = new();
        private static float s_scroll;

        public void RememberPlace()
        {
            if (_content == null)
            {
                return;
            }
            s_open.Clear();
            foreach (Section section in _sections)
            {
                if (section.Header != null && section.Header.Expanded)
                {
                    s_open.Add(section.Name);
                }
            }
            s_scroll = _content.anchoredPosition.y;
        }

        public void ReturnToPlace()
        {
            StartCoroutine(OpenPlace());
        }

        private IEnumerator OpenPlace()
        {
            // A page that is only just being made has no sections yet.
            yield return null;
            if (!AdminConfiguration.ReturnToPlace)
            {
                yield break;
            }
            AdminConfiguration.ReturnToPlace = false;
            float scroll = s_scroll;
            HashSet<string> open = new(s_open);
            foreach (Section section in _sections)
            {
                if (section.Header.Expanded != open.Contains(section.Name))
                {
                    section.Header.SetExpanded(!section.Header.Expanded);
                }
            }
            // The remembered position of the page itself is put back over the first frames.
            for (int frame = 0; frame < 5; frame++)
            {
                yield return null;
            }
            _content.anchoredPosition = new Vector2(_content.anchoredPosition.x, scroll);
            PanelScrollMemory.Adopt(_content.GetComponentInParent<ScrollRect>(true));
        }

        // ---- Bringing rows up to date ----

        private void Refresh()
        {
            bool moved = false;
            foreach (Row row in _rows)
            {
                if (row.Descriptor == null)
                {
                    continue;
                }
                if (_everything || !row.Busy())
                {
                    row.Show(Changes.Value(row.Field) ?? string.Empty);
                }
                moved |= Mark(row);
            }
            foreach (Action refresh in _refreshes)
            {
                refresh();
            }
            foreach (Section section in _sections)
            {
                if (section.State != null)
                {
                    SettingsProviderDeviceList.SetLabel(section.State, section.StateText());
                }
            }
            _everything = false;
            moved |= ApplyGates();
            RefreshBar();
            if (moved)
            {
                Relayout();
            }
        }

        /// <summary>Brings one row up to date that was made after the others.</summary>
        private void Present(Row row)
        {
            row.Show(Changes.Value(row.Field) ?? string.Empty);
            Mark(row);
            Gate gate = _gates.Find(candidate => candidate.Object == row.Descriptor.gameObject);
            gate.Object.SetActive(Has(gate.Node) && (gate.When == null || gate.When()));
        }

        /// <summary>A row whose value waits is tinted and says what the server has.</summary>
        private static bool Mark(Row row)
        {
            AdminPendingChanges.Change change = Changes.Find(row.Field);
            string text = row.Resting;
            if (change != null)
            {
                text = BasisLocalization.Get(K + (change.ChangedOnServer ? "changedMeanwhile" : "onServer"),
                    AdminPendingChanges.Shown(row.Field, row.Field.Server()));
            }
            if (change != null != row.Marked)
            {
                row.Marked = change != null;
                BasisPanelTint.Apply(row.Tint, row.Marked ? BasisPanelSeverity.Caution : BasisPanelSeverity.None);
            }
            if (string.Equals(row.Descriptor.Description ?? string.Empty, text))
            {
                return false;
            }
            row.Descriptor.SetDescription(text);
            return true;
        }

        private bool ApplyGates()
        {
            bool moved = false;
            for (int index = _gates.Count - 1; index >= 0; index--)
            {
                Gate gate = _gates[index];
                if (gate.Object == null)
                {
                    _gates.RemoveAt(index);
                    continue;
                }
                bool shown = (gate.Node == null || Has(gate.Node)) && (gate.When == null || gate.When());
                if (gate.Object.activeSelf != shown)
                {
                    gate.Object.SetActive(shown);
                    moved = true;
                }
            }
            return moved;
        }

        private void ApplyAccess()
        {
            foreach (Section section in _sections)
            {
                PanelSectionToggleHelpers.SetSectionVisible(section.Header, section.Box, section.Allowed());
            }
            ApplyGates();
            Relayout();
        }

        private void Relayout()
        {
            foreach (Section section in _sections)
            {
                if (section.Header.Expanded && section.Box.gameObject.activeInHierarchy)
                {
                    PanelElementDescriptor.RebuildLayoutChain(section.Box.ContentParent, _content);
                }
            }
        }

        // ---- Sections ----

        private Section AddSection(RectTransform parent, string name, string titleKey, Func<bool> allowed, Action<RectTransform> rows, bool holdsSections = false, bool open = false, params string[] oldNames) =>
            AddSection(parent, name, titleKey, allowed, rows, null, holdsSections, open, oldNames);

        private Section AddSection(RectTransform parent, string name, string titleKey, Func<bool> allowed, Action<RectTransform> rows, Func<RectTransform, IEnumerator> longRows, bool holdsSections, bool open, string[] oldNames)
        {
            Section section = new Section { Name = name, Allowed = allowed, Header = PanelSectionToggle.CreateNewEntry(parent) };
            section.Box = PanelSectionToggleHelpers.CreateCollapsibleContentGroup(section.Header, parent, Get(titleKey), false);
            section.Header.Descriptor.AddSearchWords(oldNames);
            _sections.Add(section);
            if (holdsSections)
            {
                rows(section.Box.ContentParent);
            }
            else if (longRows != null)
            {
                PanelSectionToggleHelpers.DeferLongRows(section.Header, section.Box, longRows, false);
            }
            else
            {
                PanelSectionToggleHelpers.DeferRows(section.Header, section.Box, content =>
                {
                    rows(content);
                    ApplyGates();
                    _everything = true;
                    Refresh();
                }, false);
            }
            PanelSectionToggleHelpers.FinalizeCollapsibleGroup(section.Header, section.Box, open, expanded =>
            {
                if (expanded)
                {
                    MarkStale();
                }
                PanelElementDescriptor.RebuildLayoutChain(section.Box.ContentParent, _content);
            });
            return section;
        }

        private static void ShowState(Section section, Func<string> text)
        {
            section.State = SettingsProviderDeviceList.CreateState(section.Header.Descriptor);
            section.StateText = text;
            SettingsProviderDeviceList.SetLabel(section.State, text());
        }

        private static Func<bool> Needs(params string[] nodes) => () => Array.Exists(nodes, Has);

        // ---- Rows of one value ----

        private Row AddRow(AdminField field, PanelElementDescriptor descriptor, string tooltipKey, Action<string> show, Func<bool> busy = null, Func<bool> when = null, string resting = null)
        {
            descriptor.SetTitle(field.Title());
            if (tooltipKey != null)
            {
                descriptor.SetTooltip(Get(tooltipKey));
            }
            Row row = new Row
            {
                Field = field,
                Descriptor = descriptor,
                Tint = BasisPanelTint.Capture(descriptor),
                Resting = resting ?? string.Empty,
                Show = show,
                Busy = busy ?? (() => false),
            };
            _rows.Add(row);
            _gates.Add(new Gate { Object = descriptor.gameObject, Node = field.Node, When = when });
            descriptor.SetDescription(row.Resting);
            return row;
        }

        private void SwitchRow(RectTransform parent, AdminField field, string tooltipKey)
        {
            PanelToggle toggle = PanelToggle.CreateNewEntry(parent);
            toggle.OnValueChanged += on => Changes.Set(field, AdminConfiguration.Text(on));
            AddRow(field, toggle.Descriptor, tooltipKey, value => ShowSwitch(toggle, value == AdminField.On), resting: Get(K + "showsValue"));
        }

        private static void ShowSwitch(PanelToggle toggle, bool on)
        {
            if (toggle.Value != on)
            {
                toggle.SetValueWithoutNotify(on);
            }
        }

        private void SliderRow(RectTransform parent, AdminField field, string tooltipKey, float min, float max, int decimals, ValueDisplayMode display)
        {
            PanelSlider slider = PanelSlider.CreateNew(PanelSlider.SliderStyles.Entry, parent);
            slider.SetSliderSettings(PanelSlider.SliderSettings.Advanced(field.Title(), min, max, decimals == 0, decimals, display));
            slider.EnableTypedEntry();
            bool dragging = false;
            slider.OnDragBegan += () => dragging = true;
            slider.OnDragEnded += () => dragging = false;
            slider.OnValueChanged += value => Changes.Set(field, AdminConfiguration.Text(value));
            Func<bool> when = field.Switch == null ? null : () => Changes.Value(field.Switch) == AdminField.On;
            Row row = AddRow(field, slider.Descriptor, tooltipKey, value =>
            {
                if (AdminConfiguration.TryNumber(value, out double number) && slider.Value != (float)number)
                {
                    slider.SetValueWithoutNotify((float)number);
                }
            }, () => dragging, when);
            if (field.Switch != null)
            {
                row.Descriptor.SearchStandIn = _rows.Find(candidate => candidate.Field == field.Switch)?.Descriptor;
            }
        }

        private void ChoiceRow(RectTransform parent, AdminField field, string tooltipKey, List<string> values, List<string> tooltips = null)
        {
            PanelDropdown dropdown = PanelDropdown.CreateNewEntry(parent);
            dropdown.AssignEntries(values, values.ConvertAll(value => field.Format(value)), tooltips);
            dropdown.OnValueChanged += value => Changes.Set(field, value);
            AddRow(field, dropdown.Descriptor, tooltipKey, value => ShowChoice(dropdown, value));
        }

        private static void ShowChoice(PanelDropdown dropdown, string value)
        {
            if (dropdown.Value != value)
            {
                dropdown.SetValueWithoutNotify(value);
            }
        }

        private const string Typed = "typed";

        /// <summary>
        /// A number with the usual values to pick from. The value the server has is always among them, exactly as it is, and
        /// the last entry opens a field for any other.
        /// </summary>
        private Row NumberRow(RectTransform parent, AdminField field, string tooltip, double min, double max, bool whole, Func<double, double[]> steps)
        {
            PanelDropdown dropdown = PanelDropdown.CreateNewEntry(parent);
            PanelTextField input = null;
            bool typing = false, wrong = false;
            string listed = null;

            string Problem(string text)
            {
                bool fits = AdminConfiguration.TryNumber((text ?? string.Empty).Trim().Replace(',', '.'), out double number)
                    && number >= min && number <= max && (!whole || number == Math.Floor(number));
                return fits ? null : BasisLocalization.Get(max >= int.MaxValue ? K + "typeAtLeast" : whole ? "ui.validation.range" : K + "typeNumber",
                    AdminConfiguration.Plain(AdminConfiguration.Text(min)), AdminConfiguration.Plain(AdminConfiguration.Text(max)));
            }

            void Type()
            {
                if (input == null)
                {
                    input = PanelTextField.CreateNewEntry(parent);
                    input.transform.SetSiblingIndex(dropdown.transform.GetSiblingIndex() + 1);
                    input.ExcludeFromShare = true;
                    input.Descriptor.SetTitle(Get(K + "typedValue"));
                    input.Descriptor.SetTooltip(tooltip);
                    input.SetValidator(Problem);
                    input._inputField.onValueChanged.AddListener(text =>
                    {
                        wrong = Problem(text) != null;
                        if (!wrong && AdminConfiguration.TryNumber(text.Trim().Replace(',', '.'), out double number))
                        {
                            Changes.Set(field, AdminConfiguration.Text(number));
                        }
                    });
                    _gates.Add(new Gate { Object = input.gameObject, Node = field.Node, When = () => typing && dropdown.gameObject.activeSelf });
                }
                input.SetValueWithoutNotify(AdminConfiguration.Plain(Changes.Value(field)));
            }

            void Show(string value)
            {
                if (value != listed)
                {
                    listed = value;
                    AdminConfiguration.TryNumber(value, out double now);
                    AdminConfiguration.TryNumber(field.Server(), out double server);
                    List<string> values = AdminSteps.Entries(steps(server), min, max, whole, value, field.Server());
                    List<string> labels = values.ConvertAll(entry => field.Format(entry));
                    values.Add(Typed);
                    labels.Add(Get(K + "typeValue"));
                    dropdown.AssignEntries(values, labels);
                }
                ShowChoice(dropdown, typing ? Typed : value);
                if (typing && input != null && !input._inputField.isFocused)
                {
                    input.SetValueWithoutNotify(AdminConfiguration.Plain(value));
                }
            }

            dropdown.OnValueChanged += value =>
            {
                typing = value == Typed;
                wrong = false;
                if (typing)
                {
                    Type();
                    ApplyGates();
                    PanelElementDescriptor.RebuildLayoutChain(parent, _content);
                    return;
                }
                Changes.Set(field, value);
            };

            Row row = AddRow(field, dropdown.Descriptor, null, Show, () => wrong || (typing && input != null && input._inputField.isFocused));
            row.Undone = () => typing = wrong = false;
            dropdown.Descriptor.SetTooltip(tooltip);
            return row;
        }

        private void NumberRow(RectTransform parent, AdminField field, string tooltipKey, double min, double max, params double[] steps) =>
            NumberRow(parent, field, Get(tooltipKey), min, max, true, _ => steps);

        private void TextRow(RectTransform parent, AdminField field, string tooltipKey, int longest, bool lines)
        {
            PanelTextField input = PanelTextField.CreateNewEntry(parent);
            TMP_InputField box = input._inputField;
            box.characterLimit = longest;
            box.lineType = lines ? TMP_InputField.LineType.MultiLineNewline : TMP_InputField.LineType.MultiLineSubmit;
            box.scrollSensitivity = 2f;
            PanelTextFieldAutoHeight height = input.gameObject.AddComponent<PanelTextFieldAutoHeight>();
            height.Initialize(box);
            box.onValueChanged.AddListener(text => Changes.Set(field, text));
            AddRow(field, input.Descriptor, tooltipKey, value =>
            {
                if (box.text != value)
                {
                    input.SetValueWithoutNotify(value);
                    height.Refresh();
                }
            }, () => box.isFocused);
        }

        /// <summary>A switch that acts at once. The server's answer moves it, so it goes back by itself when refused.</summary>
        private PanelToggle LiveSwitch(RectTransform parent, string titleKey, string tooltip, string node, Func<bool> state, Action<bool> send)
        {
            PanelToggle toggle = PanelToggle.CreateNewEntry(parent);
            toggle.Descriptor.SetTitle(Get(titleKey));
            toggle.Descriptor.SetTooltip(tooltip);
            toggle.SetValueWithoutNotify(state());
            toggle.OnValueChanged += on =>
            {
                send(on);
                toggle.SetValueWithoutNotify(state());
            };
            _gates.Add(new Gate { Object = toggle.gameObject, Node = node });
            _refreshes.Add(() =>
            {
                if (toggle != null)
                {
                    ShowSwitch(toggle, state());
                }
            });
            return toggle;
        }

        private RectTransform ButtonRow(RectTransform parent, string name, string node)
        {
            RectTransform row = PanelElementDescriptor.BuildActionRow(parent, name);
            _gates.Add(new Gate { Object = row.gameObject, Node = node });
            return row;
        }

        internal static void Confirm(string titleKey, string body, string confirmKey, Action onConfirm, bool destructive = false)
        {
            if (BasisMainMenu.Instance == null)
            {
                return;
            }
            BasisMainMenu.Instance.OpenDialogue(Get(titleKey), body, Get(confirmKey), Get("ui.cancel"), confirmed =>
            {
                if (confirmed)
                {
                    onConfirm();
                }
            }, destructive: destructive);
        }

        // ---- The bar ----

        private PanelElementDescriptor _bar;
        private float _barHeight;
        private LayoutGroup _contentLayout;
        private PanelButton _apply, _undo;

        /// <summary>Lies over the lower edge of the page, whose end can still be scrolled clear of it.</summary>
        private void BuildBar()
        {
            ScrollRect scroll = _content.GetComponentInParent<ScrollRect>(true);
            _contentLayout = _content.GetComponent<LayoutGroup>();
            _bar = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, scroll.transform);
            _bar.gameObject.name = "Changes";
            LayoutElement free = _bar.TryGetComponent(out LayoutElement given) ? given : _bar.gameObject.AddComponent<LayoutElement>();
            free.ignoreLayout = true;
            RectTransform rect = _bar.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.offsetMin = new Vector2(0f, 0f);
            rect.offsetMax = new Vector2(-25f, rect.offsetMax.y);
            if (_bar.HasElementBaseImage)
            {
                Color ground = _bar.ElementBaseImage.color;
                ground.a = 1f;
                _bar.ElementBaseImage.color = ground;
                _bar.ElementBaseImage.raycastTarget = true;
            }
            RectTransform row = PanelElementDescriptor.BuildActionRow(_bar.ContentParent, "Buttons");
            _undo = PlayerModerationTools.RowButton(row, K + "undo", K + "undo.tooltip", () =>
            {
                foreach (Row changed in _rows)
                {
                    changed.Undone?.Invoke();
                }
                _everything = true;
                AdminConfiguration.Undo();
            });
            _apply = PlayerModerationTools.RowButton(row, K + "apply", K + "apply.tooltip", AdminConfiguration.Save);
            _bar.gameObject.SetActive(false);
        }

        private void RefreshBar()
        {
            if (_bar == null)
            {
                return;
            }
            int waiting = Changes.WaitingCount;
            bool sent = Changes.AnySent;
            bool shown = waiting > 0 || sent;
            string notTaken = AdminConfiguration.NotTakenNames;
            if (shown)
            {
                _bar.SetTitle(waiting > 0 ? BasisLocalization.Get(K + "notApplied", waiting) : Get(K + "sending"));
                _bar.SetDescription(waiting > 0 && notTaken.Length > 0 ? BasisLocalization.Get(K + "notTaken", notTaken) : string.Empty);
                _apply.SetInteractable(waiting > 0);
                _undo.SetInteractable(waiting > 0);
            }
            if (_bar.gameObject.activeSelf != shown)
            {
                _bar.gameObject.SetActive(shown);
            }
            float height = 0f;
            if (shown)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(_bar.rectTransform);
                height = LayoutUtility.GetPreferredHeight(_bar.rectTransform);
                _bar.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            }
            if (_contentLayout != null && !Mathf.Approximately(height, _barHeight))
            {
                RectOffset padding = _contentLayout.padding;
                padding.bottom += Mathf.RoundToInt(height) - Mathf.RoundToInt(_barHeight);
                _contentLayout.padding = padding;
                _barHeight = height;
                LayoutRebuilder.MarkLayoutForRebuild(_content);
            }
        }
    }

    /// <summary>The values a number can be picked from.</summary>
    internal static class AdminSteps
    {
        /// <summary>1, 2 and 5 in every power of ten around a value, for a setting nobody drew up a list for.</summary>
        public static double[] Around(double value)
        {
            double power = value > 0d ? Math.Pow(10d, Math.Floor(Math.Log10(value))) : 1d;
            List<double> steps = new();
            for (double unit = power / 10d; unit < power * 11d; unit *= 10d)
            {
                steps.Add(Clean(unit));
                steps.Add(Clean(unit * 2d));
                steps.Add(Clean(unit * 5d));
            }
            return steps.ToArray();
        }

        private static double Clean(double value) => double.Parse(value.ToString("G6", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

        /// <summary>The steps within the range in order, with the given values among them exactly as they are written.</summary>
        public static List<string> Entries(double[] steps, double min, double max, bool whole, params string[] given)
        {
            SortedDictionary<double, string> entries = new();
            foreach (double step in steps)
            {
                if (step >= min && step <= max && (!whole || step == Math.Floor(step)))
                {
                    entries[step] = AdminConfiguration.Text(step);
                }
            }
            foreach (string text in given)
            {
                if (AdminConfiguration.TryNumber(text, out double number))
                {
                    entries[number] = text;
                }
            }
            return new List<string>(entries.Values);
        }
    }
}
