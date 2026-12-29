using System;
using System.Collections.Generic;
using Basis.BasisUI.Styling;
using Basis.Scripts.Avatar;
using Basis.Scripts.Debugging;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.Device_Management.Devices.Pairing;
using Basis.Scripts.Drivers;
using Basis.Scripts.TransformBinders.BoneControl;
using TMPro;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.UI;

namespace Basis.BasisUI
{
    /// <summary>
    /// The one list of controllers and trackers on the Tracker Settings page. Every device is one row, a linked pair
    /// is one row for both, and pressing the row opens everything that can be set for it.
    /// Changes update the rows in place: an open row stays open, keeps its place in the list and does not move on screen.
    /// </summary>
    [AutoStaticsCleanup]
    public static partial class SettingsProviderDeviceList
    {
        private const string NothingEntry = "(unlinked)";
        private const float IdentifyWidth = 150f, IdentifyHeight = 48f;
        private const float BarWidth = 10f, BarHeight = 52f;
        private const float ArrowRoom = 140f, StateOverhang = 60f, StateSize = 20f;

        private enum Place
        {
            Attention,
            Controllers,
            // Trackers by the body part they drive, from the top down.
            Shoulders,
            Chest,
            LowerArms,
            Hands,
            Hips,
            LowerLegs,
            Feet,
            Toes,
            Trackers
        }

        /// <summary>The caption above each <see cref="Place"/>.</summary>
        private static readonly string[] PlaceKeys =
        {
            "trackerLinking.devices.attention",
            "trackerLinking.devices.controllers",
            "settings.bodyTracking.section.shoulders.title",
            "ui.bodyRole.chest",
            "trackerLinking.devices.lowerArms",
            "trackerLinking.devices.hands",
            "ui.bodyRole.hips",
            "trackerLinking.devices.lowerLegs",
            "trackerLinking.devices.feet",
            "settings.bodyTracking.ikGizmos.toes",
            "trackerLinking.devices.trackers",
        };

        /// <summary>What the device list says about a row, worked out anew on every change.</summary>
        private struct Device
        {
            public string Key;
            public BasisInput A;
            // Null unless both halves of a pair are connected and in use.
            public BasisInput B;
            // The merged device of a pair, which is the one that holds the role.
            public BasisVirtualMidpointInput Fused;
            public string MissingPartnerId;
            public bool PartnerIgnored;
            // Free to be given a body part and a partner.
            public bool Eligible;

            public bool IsPair => B != null;
            public bool Linked => IsPair || !string.IsNullOrEmpty(MissingPartnerId);
            public BasisInput Driver => IsPair ? Fused : A;
        }

        private sealed class Row
        {
            public Device Device;
            public Place Place;
            public PanelElementDescriptor Card;
            public PanelSectionToggle Header;
            public PanelElementDescriptor Body;
            public TextMeshProUGUI State;
            public Image BarA;
            public Image BarB;

            public PanelDropdown Role;
            public PanelDropdown Partner;
            public string PartnerSignature;
            public PanelButton Identify;
            public Image IdentifyFill;
            public PanelButton Unlink;
            public SettingsProviderDeviceOverrides.Controls PartsA;
            public SettingsProviderDeviceOverrides.Controls PartsB;
            public SettingsProviderSmoothing.DeviceControls Smoothing;
            public OffsetSection[] Offsets;
            public SettingsProviderBodyParts.Controls Part;
        }

        /// <summary>One of the offsets of a row.</summary>
        private sealed class OffsetSection
        {
            public SettingsProviderDeviceOffsets.Kind Kind;
            public PanelSectionToggle Header;
            public TextMeshProUGUI State;
            public PanelElementDescriptor Body;
            public SettingsProviderDeviceOffsets.Controls Controls;
        }

        /// <summary>A body part no device drives.</summary>
        private sealed class PartRow
        {
            public BasisBoneTrackedRole Role;
            public PanelElementDescriptor Card;
            public PanelSectionToggle Header;
            public PanelElementDescriptor Body;
            public TextMeshProUGUI State;
            public SettingsProviderBodyParts.Controls Controls;
        }

        // What the group of parts without a tracker, and each part in it, is remembered as. No device is called that.
        private const string PartsKey = "\nparts";

        // Rows the player left open, by device or body part, so a list that is made again opens the same ones.
        private static readonly HashSet<string> _openDevices = new HashSet<string>();

        internal static bool IsRememberedOpen(string key) => _openDevices.Contains(key);

        internal static void RememberOpen(string key, bool open)
        {
            if (BasisMenuStateMemory.SuppressSectionWrites)
            {
                return;
            }
            if (open)
            {
                _openDevices.Add(key);
            }
            else
            {
                _openDevices.Remove(key);
            }
        }

        public static void Build(RectTransform container, RectTransform page)
        {
            if (!BasisMenuStateMemory.Enabled)
            {
                _openDevices.Clear();
            }
            new View(container, page).Start();
        }

        private sealed class View
        {
            private readonly RectTransform _page;
            private readonly PanelElementDescriptor _root;
            private readonly RectTransform _parent;
            private readonly PanelRefreshOnShow _refreshOnShow;
            private readonly List<Row> _rows = new List<Row>();
            private readonly List<Device> _devices = new List<Device>();
            private readonly HashSet<string> _taken = new HashSet<string>();
            private readonly TextMeshProUGUI[] _captions = new TextMeshProUGUI[PlaceKeys.Length];
            private readonly PanelElementDescriptor _empty;
            private SettingsProviderBodyFigure _figure;
            private readonly HashSet<BasisBoneTrackedRole> _driven = new HashSet<BasisBoneTrackedRole>();
            private readonly List<PartRow> _partRows = new List<PartRow>();
            private PanelElementDescriptor _partsCard;
            private PanelSectionToggle _partsHeader;
            private TextMeshProUGUI _partsState;
            private RectTransform _partsContent;
            private readonly BasisObservableList<BasisInput> _deviceList;
            private bool _syncing;
            private bool _subscribed;

            public View(RectTransform container, RectTransform page)
            {
                _page = page;
                _root = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, container);
                _root.SetBackgroundVisible(false);
                HideHeader(_root);
                _parent = _root.ContentParent;
                _refreshOnShow = _root.gameObject.AddComponent<PanelRefreshOnShow>();
                _refreshOnShow.OnRefresh = Refresh;
                _refreshOnShow.enabled = false;

                _empty = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, _parent);
                _empty.SetTitle(BasisLocalization.Get("trackerLinking.deviceOverrides.none"));
                _empty.SetDescription(BasisLocalization.Get("trackerLinking.devices.none.description"));

                Color caution = SettingsProviderTrackerSettings.PaletteColor(p => p.CautionColor, CautionFallback);
                for (int PlaceIndex = 0; PlaceIndex < _captions.Length; PlaceIndex++)
                {
                    string caption = BasisLocalization.Get(PlaceKeys[PlaceIndex]);
                    _captions[PlaceIndex] = CreateCaption(_root, _parent, PlaceIndex == (int)Place.Attention ? SettingsProviderTrackerSettings.Tint(caution, caption) : caption);
                }

                _deviceList = BasisDeviceManagement.Instance != null ? BasisDeviceManagement.Instance.AllInputDevices : null;
            }

            public void Start()
            {
                Refresh();
                if (_deviceList != null)
                {
                    _deviceList.OnListChanged += HandleChange;
                }
                BasisTrackerPairing.OnPairingsChanged += HandleChange;
                BasisTrackerRoleOverride.OnOverridesChanged += HandleChange;
                BasisDeviceOverrides.OnChanged += HandleChange;
                BasisTrackerIdentifyGizmos.OnIdentifyChanged += HandleChange;
                BasisLocalAvatarDriver.CalibrationComplete += HandleChange;
                BasisAvatarIKStageCalibration.OnFullBodyCalibrated += HandleChange;
                BasisDeviceOffsets.OnOffsetChanged += HandleOffsetChanged;
                BasisDeviceOffsetEditor.OnStateChanged += HandleOffsetEditorChanged;
                _subscribed = true;
                _root.OnInstanceReleased += Unsubscribe;
            }

            private void Unsubscribe()
            {
                if (!_subscribed)
                {
                    return;
                }
                _subscribed = false;
                if (_deviceList != null)
                {
                    _deviceList.OnListChanged -= HandleChange;
                }
                BasisTrackerPairing.OnPairingsChanged -= HandleChange;
                BasisTrackerRoleOverride.OnOverridesChanged -= HandleChange;
                BasisDeviceOverrides.OnChanged -= HandleChange;
                BasisTrackerIdentifyGizmos.OnIdentifyChanged -= HandleChange;
                BasisLocalAvatarDriver.CalibrationComplete -= HandleChange;
                BasisAvatarIKStageCalibration.OnFullBodyCalibrated -= HandleChange;
                BasisDeviceOffsets.OnOffsetChanged -= HandleOffsetChanged;
                BasisDeviceOffsetEditor.OnStateChanged -= HandleOffsetEditorChanged;
            }

            private bool IsReleased => _root == null || _root.IsReleased;

            private void HandleChange()
            {
                if (IsReleased)
                {
                    Unsubscribe();
                    return;
                }
                // A row only starts up under a parent that is switched on, so a hidden list waits until it is seen.
                if (!_root.gameObject.activeInHierarchy)
                {
                    _refreshOnShow.enabled = true;
                    return;
                }
                Refresh();
            }

            private void HandleOffsetChanged(string key, object source)
            {
                for (int Index = 0; Index < _rows.Count; Index++)
                {
                    Row row = _rows[Index];
                    for (int Part = 0; row.Offsets != null && Part < row.Offsets.Length; Part++)
                    {
                        OffsetSection offset = row.Offsets[Part];
                        string rowKey = OffsetKey(row, offset.Kind);
                        if (rowKey == null || (key != null && key != rowKey))
                        {
                            continue;
                        }
                        ShowOffsetState(offset, rowKey);
                        offset.Controls?.HandleOffsetChanged(source);
                    }
                }
            }

            private void HandleOffsetEditorChanged()
            {
                for (int Index = 0; Index < _rows.Count; Index++)
                {
                    OffsetSection[] offsets = _rows[Index].Offsets;
                    for (int Part = 0; offsets != null && Part < offsets.Length; Part++)
                    {
                        offsets[Part].Controls?.Refresh();
                    }
                }
            }

            // ---- The list ------------------------------------------------------------------------

            private void Refresh()
            {
                if (IsReleased || _syncing)
                {
                    return;
                }
                _syncing = true;
                try
                {
                    CollectDevices();
                    string anchorId = null;
                    float anchorHeight = 0f;
                    for (int Index = 0; Index < _rows.Count && anchorId == null; Index++)
                    {
                        if (_rows[Index].Header.Expanded)
                        {
                            anchorId = _rows[Index].Device.Key;
                            anchorHeight = HeightOnPage(_rows[Index]);
                        }
                    }
                    if (anchorId != null)
                    {
                        anchorId = FirstId(anchorId);
                    }

                    for (int Index = _rows.Count - 1; Index >= 0; Index--)
                    {
                        int found = FindDevice(_rows[Index].Device.Key);
                        if (found < 0 || !ReferenceEquals(_devices[found].A, _rows[Index].Device.A) || !ReferenceEquals(_devices[found].B, _rows[Index].Device.B))
                        {
                            Row gone = _rows[Index];
                            _rows.RemoveAt(Index);
                            gone.Card.ReleaseInstance();
                        }
                    }
                    for (int Index = 0; Index < _devices.Count; Index++)
                    {
                        Device device = _devices[Index];
                        Row row = FindRow(device.Key);
                        bool isNew = row == null;
                        if (isNew)
                        {
                            row = CreateRow(device);
                            _rows.Add(row);
                        }
                        row.Device = device;
                        // An open row stays where the player opened it, whatever its state turns into.
                        if (isNew || !row.Header.Expanded)
                        {
                            row.Place = PlaceOf(device);
                        }
                        ApplyRow(row);
                    }
                    ShowFigure();
                    ShowParts();
                    Arrange();
                    Settle();
                    if (anchorId != null)
                    {
                        KeepInPlace(anchorId, anchorHeight);
                    }
                }
                finally
                {
                    _syncing = false;
                }
            }

            private void ShowFigure()
            {
                _figure ??= new SettingsProviderBodyFigure(_parent, OpenPart);
                _figure.Clear();
                Color head = SettingsProviderTrackerSettings.PaletteColor(p => p.SuccessColor, SuccessFallback);
                int count = _deviceList != null ? _deviceList.Count : 0;
                for (int Index = 0; Index < count; Index++)
                {
                    if (_deviceList[Index] != null && !_deviceList[Index].IgnoresPose && _deviceList[Index].TryGetRole(out BasisBoneTrackedRole role) && role == BasisBoneTrackedRole.CenterEye
                        && !(_deviceList[Index] is BasisVirtualMidpointInput))
                    {
                        _figure.Mark(BasisBoneTrackedRole.Head, head, BasisLocalization.Get("trackerLinking.devices.state.driving"));
                    }
                }
                for (int Index = 0; Index < _devices.Count; Index++)
                {
                    BasisInput driver = _devices[Index].Driver;
                    if (driver != null && !driver.IgnoresPose && driver.TryGetRole(out BasisBoneTrackedRole role))
                    {
                        _figure.Mark(role, BasisTrackerIdentifyGizmos.ColorFor(_devices[Index].A), NameOf(_devices[Index]));
                    }
                }
                _figure.Show();
            }

            private void Arrange()
            {
                int sibling = 0;
                _empty.SetActive(_rows.Count == 0);
                _empty.transform.SetSiblingIndex(sibling++);
                _figure?.Transform.SetSiblingIndex(sibling++);
                for (int PlaceIndex = 0; PlaceIndex < _captions.Length; PlaceIndex++)
                {
                    Transform caption = _captions[PlaceIndex].transform;
                    caption.SetSiblingIndex(sibling++);
                    bool any = false;
                    for (int DeviceIndex = 0; DeviceIndex < _devices.Count; DeviceIndex++)
                    {
                        Row row = FindRow(_devices[DeviceIndex].Key);
                        if ((int)row.Place != PlaceIndex)
                        {
                            continue;
                        }
                        any = true;
                        row.Card.transform.SetSiblingIndex(sibling++);
                    }
                    caption.gameObject.SetActive(any);
                }
                _partsCard.transform.SetSiblingIndex(sibling);
            }

            // ---- Body parts ----------------------------------------------------------------------

            /// <summary>The part a device drives, or the one that is picked for it.</summary>
            internal static bool TryGetPart(Device device, out BasisBoneTrackedRole role)
            {
                if (device.Driver != null && !device.Driver.IgnoresDevice && device.Driver.TryGetRole(out role) && SettingsProviderBodyParts.IsPart(role))
                {
                    return true;
                }
                role = default;
                return !device.A.IgnoresDevice && (BasisTrackerRoleOverride.TryGetOverride(device.A.UniqueDeviceIdentifier, out role)
                    || (device.IsPair && BasisTrackerRoleOverride.TryGetOverride(device.B.UniqueDeviceIdentifier, out role))) && SettingsProviderBodyParts.IsPart(role);
            }

            private void ShowParts()
            {
                _driven.Clear();
                for (int Index = 0; Index < _devices.Count; Index++)
                {
                    if (TryGetPart(_devices[Index], out BasisBoneTrackedRole role))
                    {
                        _driven.Add(role);
                    }
                }
                if (_partsCard == null)
                {
                    CreateParts();
                }
                int free = 0;
                for (int Index = 0; Index < SettingsProviderBodyParts.All.Length; Index++)
                {
                    free += _driven.Contains(SettingsProviderBodyParts.All[Index]) ? 0 : 1;
                }
                SetLabel(_partsState, free.ToString());
                _partsCard.SetActive(free > 0);
                ShowPartRows();
            }

            private void CreateParts()
            {
                _partsCard = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, _parent);
                HideHeader(_partsCard);
                _partsHeader = PanelSectionToggle.CreateNewEntry(_partsCard.ContentParent);
                _partsHeader.SetTitle(BasisLocalization.Get("trackerLinking.parts.title"));
                _partsHeader.Descriptor.SetTooltip(BasisLocalization.Get("trackerLinking.parts.tooltip"));
                _partsHeader.Descriptor.AddSearchWords("settings.bodyTracking.section.perBone.title", "settings.ik.title.perBoneSettings", "settings.ik.title.calibrationSmoothing", "settings.ik.title.bone");
                _partsState = CreateState(_partsHeader.Descriptor);
                CreateBody(_partsHeader, _partsCard.ContentParent, _openDevices.Contains(PartsKey), content =>
                {
                    _partsContent = content;
                    ShowPartRows();
                }, expanded =>
                {
                    SettingsProviderDeviceList.RememberOpen(PartsKey, expanded);
                    PanelElementDescriptor.RebuildLayoutChain(expanded ? _partsContent : _partsCard.ContentParent, _page);
                });
            }

            private PartRow FindPartRow(BasisBoneTrackedRole role)
            {
                for (int Index = 0; Index < _partRows.Count; Index++)
                {
                    if (_partRows[Index].Role == role)
                    {
                        return _partRows[Index];
                    }
                }
                return null;
            }

            // A part has its rows in one place at a time, with its device or here, so that a share or a search finds the right one.
            private void ShowPartRows()
            {
                if (_partsContent == null)
                {
                    return;
                }
                int sibling = 0;
                for (int Index = 0; Index < SettingsProviderBodyParts.All.Length; Index++)
                {
                    BasisBoneTrackedRole role = SettingsProviderBodyParts.All[Index];
                    PartRow row = FindPartRow(role);
                    if (_driven.Contains(role))
                    {
                        if (row != null)
                        {
                            _partRows.Remove(row);
                            row.Card.ReleaseInstance();
                        }
                        continue;
                    }
                    if (row == null)
                    {
                        row = CreatePartRow(role);
                        _partRows.Add(row);
                    }
                    row.Card.transform.SetSiblingIndex(sibling++);
                    ShowPartState(row);
                    row.Controls?.Show(role);
                }
            }

            private PartRow CreatePartRow(BasisBoneTrackedRole role)
            {
                PartRow row = new PartRow { Role = role };
                string key = PartsKey + role;
                row.Card = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, _partsContent);
                HideHeader(row.Card);
                row.Header = PanelSectionToggle.CreateNewEntry(row.Card.ContentParent);
                row.Header.SetTitle(SettingsProviderTrackerSettings.FormatRole(role));
                row.Header.Descriptor.SetTooltip(BasisLocalization.Get("trackerLinking.parts.tooltip"));
                if (role == BasisBoneTrackedRole.LeftLowerArm || role == BasisBoneTrackedRole.RightLowerArm)
                {
                    row.Header.Descriptor.AddSearchWords("settings.bodyTracking.smoothing.group.elbows");
                }
                else if (role == BasisBoneTrackedRole.LeftLowerLeg || role == BasisBoneTrackedRole.RightLowerLeg)
                {
                    row.Header.Descriptor.AddSearchWords("settings.bodyTracking.smoothing.group.knees");
                }
                row.State = CreateState(row.Header.Descriptor);
                row.Body = CreateBody(row.Header, row.Card.ContentParent, _openDevices.Contains(key), content =>
                {
                    row.Controls = new SettingsProviderBodyParts.Controls(content, _page, role, null, () => ShowPartState(row));
                    row.Controls.Show(role);
                }, expanded =>
                {
                    SettingsProviderDeviceList.RememberOpen(key, expanded);
                    PanelElementDescriptor.RebuildLayoutChain(expanded ? row.Body.ContentParent : row.Card.ContentParent, _page);
                });
                return row;
            }

            private static void ShowPartState(PartRow row)
            {
                SettingsProviderBodyParts.Bindings part = SettingsProviderBodyParts.Find(row.Role);
                // A hand that is no body tracker is how it should be, so only the other parts say so.
                SetLabel(row.State, !part.Calibration.RawValue && !SettingsProviderBodyParts.IsHand(row.Role) ? BasisLocalization.Get("trackerLinking.parts.keptFree")
                    : part.FiltersChanged || SettingsProviderSmoothing.HasChoice(row.Role) || (part.ElbowSettle != null && part.ElbowSettle.RawValue != part.ElbowSettle.DefaultValue.GetDefault()) ? BasisLocalization.Get("trackerLinking.devices.offset.changed")
                    : string.Empty);
            }

            private void OpenPart(BasisBoneTrackedRole role)
            {
                for (int Index = 0; Index < _rows.Count; Index++)
                {
                    if (TryGetPart(_rows[Index].Device, out BasisBoneTrackedRole driven) && driven == role)
                    {
                        Open(_rows[Index].Header);
                        return;
                    }
                }
                if (!_partsHeader.Expanded)
                {
                    _partsHeader.SetExpanded(true);
                }
                if (FindPartRow(role) is PartRow row)
                {
                    Open(row.Header);
                }
            }

            private static void Open(PanelSectionToggle row)
            {
                if (!row.Expanded)
                {
                    row.SetExpanded(true);
                }
                _ = BasisMenuLocation.ShowControl(row);
            }

            private void Settle()
            {
                if (_figure != null)
                {
                    PanelElementDescriptor.RebuildLayoutChain(_figure.Content, _parent);
                }
                for (int Index = 0; Index < _rows.Count; Index++)
                {
                    Row row = _rows[Index];
                    for (int Part = 0; row.Offsets != null && Part < row.Offsets.Length; Part++)
                    {
                        OffsetSection offset = row.Offsets[Part];
                        if (offset.Header.Expanded)
                        {
                            PanelElementDescriptor.RebuildLayoutChain(offset.Body.ContentParent, row.Body.ContentParent);
                        }
                    }
                    row.PartsA?.Settle(row.Body.ContentParent);
                    row.PartsB?.Settle(row.Body.ContentParent);
                    PanelElementDescriptor.RebuildLayoutChain(row.Header.Expanded ? row.Body.ContentParent : row.Card.ContentParent, _parent);
                }
                for (int Index = 0; Index < _partRows.Count; Index++)
                {
                    PartRow row = _partRows[Index];
                    PanelElementDescriptor.RebuildLayoutChain(row.Header.Expanded ? row.Body.ContentParent : row.Card.ContentParent, _partsContent);
                }
                PanelElementDescriptor.RebuildLayoutChain(_partsHeader.Expanded && _partsContent != null ? _partsContent : _partsCard.ContentParent, _parent);
                PanelElementDescriptor.RebuildLayoutChain(_parent, _page);
            }

            private float HeightOnPage(Row row)
            {
                return _page.parent != null ? _page.parent.InverseTransformPoint(row.Header.transform.position).y : 0f;
            }

            private void KeepInPlace(string id, float before)
            {
                for (int Index = 0; Index < _rows.Count; Index++)
                {
                    Row row = _rows[Index];
                    if (!row.Header.Expanded || !Holds(row.Device, id))
                    {
                        continue;
                    }
                    float moved = HeightOnPage(row) - before;
                    if (Mathf.Abs(moved) > 0.5f)
                    {
                        Vector2 position = _page.anchoredPosition;
                        position.y = Mathf.Max(0f, position.y - moved);
                        _page.anchoredPosition = position;
                    }
                    return;
                }
            }

            private static string FirstId(string key)
            {
                int split = key.IndexOf('\n');
                return split < 0 ? key : key.Substring(0, split);
            }

            private static bool Holds(Device device, string id)
            {
                return device.A.UniqueDeviceIdentifier == id || (device.IsPair && device.B.UniqueDeviceIdentifier == id);
            }

            private Row FindRow(string key)
            {
                for (int Index = 0; Index < _rows.Count; Index++)
                {
                    if (_rows[Index].Device.Key == key)
                    {
                        return _rows[Index];
                    }
                }
                return null;
            }

            private int FindDevice(string key)
            {
                for (int Index = 0; Index < _devices.Count; Index++)
                {
                    if (_devices[Index].Key == key)
                    {
                        return Index;
                    }
                }
                return -1;
            }

            private void CollectDevices()
            {
                _devices.Clear();
                _taken.Clear();
                if (_deviceList == null)
                {
                    return;
                }
                int count = _deviceList.Count;
                for (int Index = 0; Index < count; Index++)
                {
                    BasisInput input = _deviceList[Index];
                    if (!IsListed(input) || _taken.Contains(input.UniqueDeviceIdentifier))
                    {
                        continue;
                    }
                    Device device = new Device { A = input, Eligible = IsEligible(input) };
                    if (device.Eligible && BasisTrackerPairing.TryGetPartner(input.UniqueDeviceIdentifier, out string partnerId))
                    {
                        BasisInput partner = FindById(partnerId);
                        if (partner != null && IsEligible(partner))
                        {
                            bool canonical = BasisTrackerPairing.IsCanonical(input.UniqueDeviceIdentifier);
                            device.A = canonical ? input : partner;
                            device.B = canonical ? partner : input;
                            device.Fused = FindFused(device.A, device.B);
                            _taken.Add(partnerId);
                        }
                        else
                        {
                            device.MissingPartnerId = partnerId;
                            device.PartnerIgnored = partner != null && partner.IgnoresDevice;
                        }
                    }
                    _taken.Add(input.UniqueDeviceIdentifier);
                    device.Key = device.IsPair
                        ? device.A.UniqueDeviceIdentifier + "\n" + device.B.UniqueDeviceIdentifier
                        : device.A.UniqueDeviceIdentifier + (device.A.IsHandDevice ? "\nhand" : string.Empty);
                    _devices.Add(device);
                }
            }

            private BasisInput FindById(string id)
            {
                int count = _deviceList.Count;
                for (int Index = 0; Index < count; Index++)
                {
                    BasisInput input = _deviceList[Index];
                    if (input != null && !(input is BasisVirtualMidpointInput) && input.UniqueDeviceIdentifier == id)
                    {
                        return input;
                    }
                }
                return null;
            }

            private BasisVirtualMidpointInput FindFused(BasisInput a, BasisInput b)
            {
                int count = _deviceList.Count;
                for (int Index = 0; Index < count; Index++)
                {
                    if (_deviceList[Index] is BasisVirtualMidpointInput midpoint
                        && ((ReferenceEquals(midpoint.PartnerA, a) && ReferenceEquals(midpoint.PartnerB, b))
                            || (ReferenceEquals(midpoint.PartnerA, b) && ReferenceEquals(midpoint.PartnerB, a))))
                    {
                        return midpoint;
                    }
                }
                return null;
            }

            // ---- A row ---------------------------------------------------------------------------

            private Row CreateRow(Device device)
            {
                Row row = new Row { Device = device };
                row.Card = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, _parent);
                HideHeader(row.Card);
                row.Header = PanelSectionToggle.CreateNewEntry(row.Card.ContentParent);
                row.Header.Descriptor.DisableRichText();
                row.Header.Descriptor.SetTooltip(BasisLocalization.Get("trackerLinking.devices.row.tooltip"));
                row.State = CreateState(row.Header.Descriptor);
                CreateBars(row);
                row.Identify = CreateIdentifyButton(row);

                bool open = _openDevices.Contains(device.A.UniqueDeviceIdentifier) || (device.IsPair && _openDevices.Contains(device.B.UniqueDeviceIdentifier));
                row.Body = CreateBody(row.Header, row.Card.ContentParent, open, content => BuildBody(row, content), expanded =>
                {
                    if (!BasisMenuStateMemory.SuppressSectionWrites)
                    {
                        RememberOpen(row.Device, expanded);
                    }
                    if (expanded)
                    {
                        ApplyBody(row);
                    }
                    PanelElementDescriptor.RebuildLayoutChain(expanded ? row.Body.ContentParent : row.Card.ContentParent, _page);
                });
                return row;
            }

            private static void RememberOpen(Device device, bool open)
            {
                _openDevices.Remove(device.A.UniqueDeviceIdentifier);
                if (device.IsPair)
                {
                    _openDevices.Remove(device.B.UniqueDeviceIdentifier);
                }
                if (open)
                {
                    _openDevices.Add(device.A.UniqueDeviceIdentifier);
                }
            }

            private void ApplyRow(Row row)
            {
                Device device = row.Device;
                Describe(device, out string drives, out string state, out Color color);
                row.Header.SetTitle(NameOf(device));
                row.Header.Descriptor.SetDescription(drives);
                row.State.color = color;
                SetLabel(row.State, state);
                row.BarA.color = BasisTrackerIdentifyGizmos.ColorFor(device.A);
                row.BarB.gameObject.SetActive(device.IsPair);
                if (device.IsPair)
                {
                    row.BarB.color = BasisTrackerIdentifyGizmos.ColorFor(device.B);
                }
                ApplyIdentify(row);
                ApplyBody(row);
            }

            private static string NameOf(Device device)
            {
                string name = SettingsProviderTrackerSettings.BuildTrackerLabel(device.A);
                return device.IsPair ? name + "  +  " + SettingsProviderTrackerSettings.BuildTrackerLabel(device.B) : name;
            }

            private void BuildBody(Row row, RectTransform content)
            {
                Device device = row.Device;
                string idA = device.A.UniqueDeviceIdentifier;
                string idB = device.IsPair ? device.B.UniqueDeviceIdentifier : null;
                bool canTrack = !HasFixedRole(device.A);

                if (canTrack)
                {
                    row.Role = CreateRoleDropdown(content, idA, idB);
                    if (!device.IsPair)
                    {
                        row.Partner = CreatePartnerDropdown(content, idA);
                    }
                }
                row.Smoothing = new SettingsProviderSmoothing.DeviceControls(content, _page, () => row.Device.Driver);
                row.Part = new SettingsProviderBodyParts.Controls(content, _page, TryGetPart(device, out BasisBoneTrackedRole part) ? part : BasisBoneTrackedRole.Hips, () => row.Device.Driver, null);
                row.PartsA = new SettingsProviderDeviceOverrides.Controls(content, _page, device.A, device.IsPair);
                if (device.IsPair)
                {
                    row.PartsB = new SettingsProviderDeviceOverrides.Controls(content, _page, device.B, true);
                }

                row.Offsets = new[]
                {
                    CreateOffset(row, content, SettingsProviderDeviceOffsets.Kind.Device),
                    CreateOffset(row, content, SettingsProviderDeviceOffsets.Kind.Hand),
                    CreateOffset(row, content, SettingsProviderDeviceOffsets.Kind.Pointer),
                };

                if (canTrack)
                {
                    row.Unlink = PanelButton.CreateNew(content);
                    row.Unlink.Descriptor.SetTitle(BasisLocalization.Get("trackerLinking.unlink"));
                    row.Unlink.Descriptor.SetTooltip(BasisLocalization.Get("trackerLinking.unlink.tooltip"));
                    row.Unlink.SetIcon(AddressableAssets.Sprites.Unlink);
                    if (row.Unlink.ButtonStyling != null)
                    {
                        row.Unlink.ButtonStyling.SetStyle("Button Danger");
                    }
                    row.Unlink.OnClicked += () => BasisTrackerPairing.Unlink(idA);
                }
                ApplyBody(row);
            }

            private void ApplyBody(Row row)
            {
                if (row.PartsA == null)
                {
                    return;
                }
                bool wasSyncing = _syncing;
                _syncing = true;
                Device device = row.Device;
                if (row.Role != null)
                {
                    row.Role.Descriptor.SetActive(device.Eligible);
                    row.Role.SetValueWithoutNotify(SettingsProviderTrackerSettings.CurrentRoleOverride(device.A, device.B));
                    row.Unlink.Descriptor.SetActive(device.Linked);
                }
                if (row.Partner != null)
                {
                    bool offered = device.Eligible && !device.Linked;
                    row.Partner.Descriptor.SetActive(offered);
                    if (offered)
                    {
                        AssignPartners(row);
                        row.Partner.SetValueWithoutNotify(NothingEntry);
                    }
                }
                row.Smoothing.Apply();
                row.Part.Show(TryGetPart(device, out BasisBoneTrackedRole part) ? part : (BasisBoneTrackedRole?)null);
                row.PartsA.Part = TryGetPart(device, out part) ? part : (BasisBoneTrackedRole?)null;
                row.PartsA.Apply();
                row.PartsB?.Apply();

                for (int Part = 0; Part < row.Offsets.Length; Part++)
                {
                    OffsetSection offset = row.Offsets[Part];
                    string offsetKey = OffsetKey(row, offset.Kind);
                    offset.Header.gameObject.SetActive(offsetKey != null);
                    offset.Body.SetActive(offsetKey != null && offset.Header.Expanded);
                    ShowOffsetState(offset, offsetKey);
                    offset.Controls?.Refresh();
                }
                _syncing = wasSyncing;
            }

            private OffsetSection CreateOffset(Row row, RectTransform content, SettingsProviderDeviceOffsets.Kind kind)
            {
                OffsetSection offset = new OffsetSection { Kind = kind, Header = PanelSectionToggle.CreateNewEntry(content) };
                offset.Header.SetTitle(BasisLocalization.Get(SettingsProviderDeviceOffsets.TitleKey(kind)));
                offset.Header.Descriptor.SetTooltip(kind == SettingsProviderDeviceOffsets.Kind.Device
                    ? WithOldName("trackerLinking.deviceOffsets.tooltip", "trackerLinking.deviceOffsets")
                    : BasisLocalization.Get(SettingsProviderDeviceOffsets.TitleKey(kind) + ".tooltip"));
                offset.State = CreateState(offset.Header.Descriptor);
                offset.Body = CreateBody(offset.Header, content, false,
                    offsetContent => offset.Controls = new SettingsProviderDeviceOffsets.Controls(offsetContent, () => OffsetKey(row, kind), kind),
                    expanded =>
                    {
                        offset.Controls?.Refresh();
                        PanelElementDescriptor.RebuildLayoutChain(expanded ? offset.Body.ContentParent : row.Body.ContentParent, _page);
                    });
                return offset;
            }

            private static string OffsetKey(Row row, SettingsProviderDeviceOffsets.Kind kind)
            {
                BasisInput driver = row.Device.Driver;
                string key = driver == null || !driver.TryGetRole(out _) ? null
                    : kind == SettingsProviderDeviceOffsets.Kind.Hand ? driver.HandOffsetKey
                    : kind == SettingsProviderDeviceOffsets.Kind.Pointer ? driver.PointerOffsetKey
                    : driver.DeviceOffsetKey;
                return string.IsNullOrEmpty(key) ? null : key;
            }

            private static void ShowOffsetState(OffsetSection offset, string key)
            {
                SetLabel(offset.State, BasisLocalization.Get(SettingsProviderDeviceOffsets.HasOffset(key)
                    ? "trackerLinking.devices.offset.changed"
                    : "trackerLinking.devices.offset.none"));
            }

            private PanelDropdown CreateRoleDropdown(RectTransform parent, string idA, string idB)
            {
                PanelDropdown dropdown = PanelDropdown.CreateNewEntry(parent);
                dropdown.ShareHooks = new PanelShareHooks { LocationOnly = true };
                dropdown.Descriptor.SetTitle(BasisLocalization.Get("trackerLinking.devices.bodyPart"));
                dropdown.Descriptor.SetTooltip(BasisLocalization.Get("trackerLinking.devices.bodyPart.description") + "\n" + WithOldName(idB != null ? "trackerLinking.roleOverridePair.tooltip" : "trackerLinking.roleOverrideLabel.tooltip", "trackerLinking.roleOverrideLabel"));
                SettingsProviderTrackerSettings.AssignRoleEntries(dropdown);
                dropdown.OnValueChanged += value =>
                {
                    if (_syncing)
                    {
                        return;
                    }
                    // Calibration reads the override of the first half and then of the second. Writing one and clearing
                    // the other keeps a stale one from outliving a switch back to Automatic.
                    if (SettingsProviderTrackerSettings.TryParseOverrideRole(value, out BasisBoneTrackedRole role))
                    {
                        SettingsProviderBodyParts.AllowAtCalibration(role);
                        BasisTrackerRoleOverride.SetOverride(idA, role);
                    }
                    else
                    {
                        BasisTrackerRoleOverride.ClearOverride(idA);
                    }
                    if (idB != null)
                    {
                        BasisTrackerRoleOverride.ClearOverride(idB);
                    }
                };
                return dropdown;
            }

            private PanelDropdown CreatePartnerDropdown(RectTransform parent, string id)
            {
                PanelDropdown dropdown = PanelDropdown.CreateNewEntry(parent);
                dropdown.ShareHooks = new PanelShareHooks { LocationOnly = true };
                dropdown.Descriptor.SetTitle(BasisLocalization.Get("trackerLinking.devices.pairWith"));
                dropdown.Descriptor.SetTooltip(BasisLocalization.Get("trackerLinking.devices.pairWith.description") + "\n" + WithOldName("trackerLinking.linkLabel.tooltip", "trackerLinking.linkLabel"));
                dropdown.OnValueChanged += value =>
                {
                    if (!_syncing && !string.IsNullOrEmpty(value) && value != NothingEntry)
                    {
                        BasisTrackerPairing.Link(id, value);
                    }
                };
                return dropdown;
            }

            /// <summary>
            /// Only free trackers are offered: picking one that has a partner would break up a pair the player never touched.
            /// </summary>
            private void AssignPartners(Row row)
            {
                List<string> entries = new List<string> { NothingEntry };
                List<string> labels = new List<string> { BasisLocalization.Get("trackerLinking.devices.pairWith.nothing") };
                for (int Index = 0; Index < _devices.Count; Index++)
                {
                    Device other = _devices[Index];
                    if (!other.Eligible || other.Linked || ReferenceEquals(other.A, row.Device.A))
                    {
                        continue;
                    }
                    entries.Add(other.A.UniqueDeviceIdentifier);
                    labels.Add(SettingsProviderTrackerSettings.BuildTrackerLabel(other.A));
                }
                string signature = string.Join("\n", entries);
                if (signature == row.PartnerSignature)
                {
                    return;
                }
                row.PartnerSignature = signature;
                row.Partner.AssignEntries(entries, labels);
            }
        }

        // ---- What a device is doing --------------------------------------------------------------

        private static readonly Color SuccessFallback = new Color(0.09f, 0.8f, 0.47f);
        private static readonly Color CautionFallback = new Color(1f, 0.82f, 0.34f);

        private static void Describe(Device device, out string drives, out string state, out Color color)
        {
            Color success = SettingsProviderTrackerSettings.PaletteColor(p => p.SuccessColor, SuccessFallback);
            Color caution = SettingsProviderTrackerSettings.PaletteColor(p => p.CautionColor, CautionFallback);
            Color muted = SettingsProviderTrackerSettings.PaletteColor(p => p.FontColor2, SettingsProviderTrackerSettings.MutedFallback);

            drives = BasisLocalization.Get("trackerLinking.devices.drives.nothing");
            if (device.IsPair)
            {
                if (TryGetBodyRole(device.Fused, out BasisBoneTrackedRole fusedRole))
                {
                    drives = BasisLocalization.Get("trackerLinking.devices.drives.pair", SettingsProviderTrackerSettings.FormatRole(fusedRole));
                    state = BasisLocalization.Get("trackerLinking.devices.state.driving");
                    color = success;
                    return;
                }
                drives = BasisLocalization.Get("trackerLinking.devices.drives.pairNothing");
                state = BasisLocalization.Get("trackerLinking.devices.state.waiting");
                color = caution;
                return;
            }

            BasisInput input = device.A;
            if (input.IgnoresDevice)
            {
                state = BasisLocalization.Get("trackerLinking.deviceOverrides.status.ignored");
                color = muted;
                return;
            }

            bool hasRole = input.TryGetRole(out BasisBoneTrackedRole role);
            if (hasRole)
            {
                drives = BasisLocalization.Get("trackerLinking.devices.drives", SettingsProviderTrackerSettings.FormatRole(role));
                if (input.HasRoleOverride)
                {
                    drives = $"{drives} ({BasisLocalization.Get("trackerLinking.deviceOverrides.status.override")})";
                }
            }
            if (!string.IsNullOrEmpty(device.MissingPartnerId))
            {
                state = BasisLocalization.Get(device.PartnerIgnored ? "trackerLinking.devices.state.partnerIgnored" : "trackerLinking.devices.state.partnerOffline");
                color = caution;
                return;
            }
            if (hasRole)
            {
                state = BasisLocalization.Get(input.IgnoresPose ? "trackerLinking.devices.state.poseIgnored" : "trackerLinking.devices.state.driving");
                color = input.IgnoresPose ? caution : success;
                return;
            }
            if (BasisTrackerRoleOverride.TryGetOverride(input.UniqueDeviceIdentifier, out BasisBoneTrackedRole chosen))
            {
                drives = BasisLocalization.Get("trackerLinking.devices.drives.chosen", SettingsProviderTrackerSettings.FormatRole(chosen));
                state = BasisLocalization.Get(BasisSettingsDefaults.IsRoleEnabledForCalibration(chosen) ? "trackerLinking.devices.state.waiting" : "trackerLinking.parts.keptFree");
                color = caution;
                return;
            }
            state = BasisLocalization.Get("trackerLinking.devices.state.unassigned");
            color = device.Eligible ? caution : muted;
        }

        private static Place PlaceOf(Device device)
        {
            bool attention;
            if (device.IsPair)
            {
                attention = !TryGetBodyRole(device.Fused, out _);
            }
            else
            {
                attention = !device.A.IgnoresDevice
                    && (!string.IsNullOrEmpty(device.MissingPartnerId) || (device.Eligible && !device.A.TryGetRole(out _)));
            }
            if (attention)
            {
                return Place.Attention;
            }
            if (!device.IsPair && device.A.IsHandDevice)
            {
                return Place.Controllers;
            }
            return View.TryGetPart(device, out BasisBoneTrackedRole part) ? PlaceOf(part) : Place.Trackers;
        }

        private static Place PlaceOf(BasisBoneTrackedRole part)
        {
            switch (part)
            {
                case BasisBoneTrackedRole.LeftShoulder:
                case BasisBoneTrackedRole.RightShoulder:
                    return Place.Shoulders;
                case BasisBoneTrackedRole.Chest:
                    return Place.Chest;
                case BasisBoneTrackedRole.LeftLowerArm:
                case BasisBoneTrackedRole.RightLowerArm:
                    return Place.LowerArms;
                case BasisBoneTrackedRole.LeftHand:
                case BasisBoneTrackedRole.RightHand:
                    return Place.Hands;
                case BasisBoneTrackedRole.Hips:
                    return Place.Hips;
                case BasisBoneTrackedRole.LeftLowerLeg:
                case BasisBoneTrackedRole.RightLowerLeg:
                    return Place.LowerLegs;
                case BasisBoneTrackedRole.LeftFoot:
                case BasisBoneTrackedRole.RightFoot:
                    return Place.Feet;
                case BasisBoneTrackedRole.LeftToes:
                case BasisBoneTrackedRole.RightToes:
                    return Place.Toes;
                default:
                    return Place.Trackers;
            }
        }

        /// <summary>A new merged device starts out as the eyes for want of a role, so only a body part counts.</summary>
        private static bool TryGetBodyRole(BasisInput input, out BasisBoneTrackedRole role)
        {
            if (input != null && input.TryGetRole(out role) && BasisBoneTrackedRoleCommonCheck.CheckItsFBTracker(role))
            {
                return true;
            }
            role = BasisBoneTrackedRole.CenterEye;
            return false;
        }

        private static bool HasFixedRole(BasisInput input)
        {
            return input.DeviceMatchSettings != null && input.DeviceMatchSettings.HasTrackedRole;
        }

        private static bool IsHead(BasisBoneTrackedRole role)
        {
            return role == BasisBoneTrackedRole.CenterEye || role == BasisBoneTrackedRole.Head;
        }

        private static bool IsListed(BasisInput input)
        {
            if (input == null || string.IsNullOrEmpty(input.UniqueDeviceIdentifier) || input is BasisVirtualMidpointInput || input is BasisTouchInputDevice)
            {
                return false;
            }
            return !(input.HasNaturalRole && IsHead(input.NaturalRole)) && !(input.TryGetRole(out BasisBoneTrackedRole role) && IsHead(role));
        }

        /// <summary>
        /// Free for calibration to use: not ignored, not made a hand by the player, and not a device whose model says what it is.
        /// </summary>
        private static bool IsEligible(BasisInput input)
        {
            return IsListed(input) && !input.IgnoresDevice && !input.HasRoleOverride && !HasFixedRole(input);
        }

        // ---- Drawing -----------------------------------------------------------------------------

        /// <summary>A line of help with the name the setting used to have, so that search still finds it by that name.</summary>
        internal static string WithOldName(string tooltipKey, string oldNameKey)
        {
            return BasisLocalization.Get(tooltipKey) + "\n" + BasisLocalization.Get("trackerLinking.alsoCalled", BasisLocalization.Get(oldNameKey));
        }

        /// <summary>Sits in the row's heading, left of its state, so a device can be found without opening its row. For a pair it lights up both halves.</summary>
        private static PanelButton CreateIdentifyButton(Row row)
        {
            PanelElementDescriptor header = row.Header.Descriptor;
            Transform titles = header.TitleLabel.transform.parent;
            GameObject place = new GameObject("Light Up", typeof(RectTransform)) { layer = header.gameObject.layer };
            place.transform.SetParent(titles.parent, false);
            place.transform.SetSiblingIndex(titles.GetSiblingIndex() + 1);
            LayoutElement layout = place.AddComponent<LayoutElement>();
            layout.minWidth = layout.preferredWidth = IdentifyWidth + StateOverhang;
            layout.flexibleWidth = 0f;
            // The state reaches into this place now and no longer into the title.
            Vector4 margin = header.TitleLabel.margin;
            margin.z = 12f;
            header.TitleLabel.margin = margin;

            PanelButton button = PanelButton.CreateNew(PanelButton.ButtonStyles.StandardButton, place.transform);
            RectTransform rect = button.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 0.5f);
            rect.sizeDelta = new Vector2(IdentifyWidth, IdentifyHeight);
            rect.anchoredPosition = new Vector2(IdentifyWidth * rect.pivot.x, IdentifyHeight * (rect.pivot.y - 0.5f));
            button.Descriptor.SetTooltip(WithOldName("trackerLinking.identifyLabel.tooltip", "trackerLinking.identifyLabel"));
            TextMeshProUGUI label = button.Descriptor.TitleLabel;
            if (label != null)
            {
                label.textWrappingMode = TextWrappingModes.NoWrap;
                label.overflowMode = TextOverflowModes.Ellipsis;
                label.enableAutoSizing = true;
                label.fontSizeMin = StateSize * 0.6f;
                label.fontSizeMax = StateSize * 1.1f;
                label.margin = new Vector4(8f, 0f, 8f, 0f);
            }
            button.OnClicked += () =>
            {
                Device device = row.Device;
                bool show = !IsLitUp(device);
                LightUp(device.A, show);
                LightUp(device.B, show);
            };
            row.IdentifyFill = CreateFill(button);
            return button;
        }

        /// <summary>Lies over the button's own background and under its text, in the colour the device lights up in.</summary>
        private static Image CreateFill(PanelButton button)
        {
            GameObject fillObject = new GameObject("Lit", typeof(RectTransform)) { layer = button.gameObject.layer };
            fillObject.transform.SetParent(button.transform, false);
            fillObject.transform.SetAsFirstSibling();
            fillObject.AddComponent<LayoutElement>().ignoreLayout = true;
            RectTransform rect = (RectTransform)fillObject.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            Image fill = fillObject.AddComponent<Image>();
            fill.raycastTarget = false;
            fill.enabled = false;
            Image shape = button.ButtonComponent != null ? button.ButtonComponent.image : null;
            if (shape != null)
            {
                fill.material = shape.material;
                fill.sprite = shape.sprite;
                fill.type = shape.type;
                fill.pixelsPerUnitMultiplier = shape.pixelsPerUnitMultiplier;
            }
            return fill;
        }

        private static bool IsLitUp(Device device)
        {
            return BasisTrackerIdentifyGizmos.IsShowing(device.A) && (device.B == null || BasisTrackerIdentifyGizmos.IsShowing(device.B));
        }

        private static void LightUp(BasisInput input, bool show)
        {
            if (input != null && BasisTrackerIdentifyGizmos.IsShowing(input) != show)
            {
                BasisTrackerIdentifyGizmos.Toggle(input);
            }
        }

        private static void ApplyIdentify(Row row)
        {
            SettingsProviderTrackerSettings.ApplyIdentifyVisual(row.Identify, row.IdentifyFill, row.Device.A, IsLitUp(row.Device));
        }

        internal static void HideHeader(PanelElementDescriptor group)
        {
            if (group.Header != null)
            {
                group.Header.gameObject.SetActive(false);
            }
        }

        /// <summary>
        /// The part of a row that opens. Whether it is open is kept by device and not under the row's title, which is
        /// what the page's own sections do, since the title is the name of a device that comes and goes.
        /// </summary>
        internal static PanelElementDescriptor CreateBody(PanelSectionToggle header, RectTransform parent, bool open, Action<RectTransform> build, Action<bool> onExpanded)
        {
            PanelElementDescriptor body = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, parent);
            body.SetBackgroundVisible(false);
            HideHeader(body);
            header.RegisterContentContainer(body);
            header.DividerManager.SetHidden(true);
            PanelSectionToggleHelpers.DeferRows(header, body, build);
            body.SetActive(open);
            header.SetExpandedWithoutNotify(open);
            if (open && !PanelSectionToggleHelpers.LeaveOpenRows)
            {
                header.BuildDeferredContent();
            }
            header.OnExpandedChanged += expanded =>
            {
                body.SetActive(expanded);
                onExpanded(expanded);
            };
            return body;
        }

        /// <summary>The state at the right of a row, in the free space beside its arrow.</summary>
        internal static TextMeshProUGUI CreateState(PanelElementDescriptor header)
        {
            Transform titles = header.TitleLabel.transform.parent;
            Transform line = titles.parent;
            Transform control = line != null && titles.GetSiblingIndex() + 1 < line.childCount ? line.GetChild(titles.GetSiblingIndex() + 1) : header.transform;
            TextMeshProUGUI label = CreateLabel("State", control, header.DescriptionLabel != null ? header.DescriptionLabel : header.TitleLabel);
            label.alignment = TextAlignmentOptions.MidlineRight;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.enableAutoSizing = true;
            label.fontSizeMin = StateSize * 0.7f;
            label.fontSizeMax = StateSize;
            RectTransform rect = label.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(-StateOverhang, 0f);
            rect.offsetMax = new Vector2(-ArrowRoom, 0f);
            Vector4 margin = header.TitleLabel.margin;
            margin.z = Mathf.Max(margin.z, StateOverhang + 12f);
            header.TitleLabel.margin = margin;
            return label;
        }

        /// <summary>Grabbing a device reports its offset every frame, and the label lays itself out again for the same text.</summary>
        internal static void SetLabel(TextMeshProUGUI label, string text)
        {
            if (label.text != text)
            {
                label.SetText(text);
            }
        }

        internal static TextMeshProUGUI CreateLabel(string name, Transform parent, TextMeshProUGUI like)
        {
            GameObject labelObject = new GameObject(name, typeof(RectTransform)) { layer = parent.gameObject.layer };
            labelObject.transform.SetParent(parent, false);
            TextMeshProUGUI label = labelObject.AddComponent<TextMeshProUGUI>();
            label.raycastTarget = false;
            label.font = like.font;
            label.fontSharedMaterial = like.fontSharedMaterial;
            label.fontStyle = like.fontStyle;
            label.fontSize = like.fontSize;
            label.color = like.color;
            return label;
        }

        internal static TextMeshProUGUI CreateCaption(PanelElementDescriptor like, RectTransform parent, string text)
        {
            TextMeshProUGUI label = CreateLabel("Caption", parent, like.DescriptionLabel);
            label.alignment = TextAlignmentOptions.BottomLeft;
            label.margin = new Vector4(8f, 6f, 8f, 0f);
            label.SetText(text);
            return label;
        }

        private static void CreateBars(Row row)
        {
            RectTransform line = row.Header.Descriptor.Header != null ? row.Header.Descriptor.Header : row.Header.Descriptor.rectTransform;
            GameObject bars = new GameObject("Colour", typeof(RectTransform)) { layer = line.gameObject.layer };
            bars.transform.SetParent(line, false);
            bars.transform.SetAsFirstSibling();
            ((RectTransform)bars.transform).sizeDelta = new Vector2(BarWidth, BarHeight);
            LayoutElement layout = bars.AddComponent<LayoutElement>();
            layout.minWidth = layout.preferredWidth = BarWidth;
            layout.minHeight = layout.preferredHeight = BarHeight;
            layout.flexibleHeight = 0f;
            VerticalLayoutGroup group = bars.AddComponent<VerticalLayoutGroup>();
            group.spacing = 3f;
            group.childControlWidth = group.childControlHeight = true;
            group.childForceExpandWidth = group.childForceExpandHeight = true;
            row.BarA = CreateBar(bars.transform, row.Card);
            row.BarB = CreateBar(bars.transform, row.Card);
        }

        internal static Image CreateBar(Transform parent, PanelElementDescriptor card)
        {
            GameObject bar = new GameObject("Bar", typeof(RectTransform)) { layer = parent.gameObject.layer };
            bar.transform.SetParent(parent, false);
            Image image = bar.AddComponent<Image>();
            image.raycastTarget = false;
            // Asked from the card itself: its ElementBaseImage is only filled in by the editor.
            if (card.TryGetComponent(out Image shape))
            {
                image.material = shape.material;
                image.sprite = shape.sprite;
                image.type = Image.Type.Sliced;
                image.pixelsPerUnitMultiplier = SquareCorners(2f);
            }
            return image;
        }

        /// <summary>The menu's round picture has corners of 50 units. This makes them as small as <paramref name="radius"/>.</summary>
        internal static float SquareCorners(float radius) => 50f / radius;
    }

    /// <summary>Switched on while its list is hidden and out of date; brings it up to date once when it is seen, then switches itself off.</summary>
    internal sealed class PanelRefreshOnShow : MonoBehaviour
    {
        public Action OnRefresh;

        private void LateUpdate()
        {
            enabled = false;
            OnRefresh?.Invoke();
        }
    }

    /// <summary>Asks for a refresh a few times a second, only while it is on screen. For a state that nothing announces.</summary>
    internal sealed class PanelSlowRefresh : MonoBehaviour
    {
        private const float Interval = 0.5f;

        public Action OnRefresh;

        private float _next;

        private void OnEnable()
        {
            _next = 0f;
        }

        private void Update()
        {
            if (Time.unscaledTime < _next)
            {
                return;
            }
            _next = Time.unscaledTime + Interval;
            OnRefresh?.Invoke();
        }
    }
}
