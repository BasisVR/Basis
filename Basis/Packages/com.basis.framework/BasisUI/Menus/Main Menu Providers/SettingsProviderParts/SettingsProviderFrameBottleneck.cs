using Unity.Scripting.LifecycleManagement;
using System;
using System.Collections.Generic;
using Basis.Scripts.Drivers;
using TMPro;
using UnityEngine;

namespace Basis.BasisUI
{
    [AutoStaticsCleanup]
    public static partial class SettingsProviderFrameBottleneck
    {
        private const float RefreshSeconds = 0.25f;
        private const float FirstRefreshSeconds = 1f;
        private const int RefreshesBeforeFreeze = 2;
        private const float TitleMinFontShare = 0.6f;
        private const int RefreshesBeforeVerdictChange = 4;
        private const BasisFrameBottleneckKind UnsetKind = (BasisFrameBottleneckKind)(-1);

        [NoAutoStaticsCleanup] private static readonly BasisFrameBottleneckKind[] AllKinds =
        {
            BasisFrameBottleneckKind.Measuring,
            BasisFrameBottleneckKind.Cpu,
            BasisFrameBottleneckKind.Gpu,
            BasisFrameBottleneckKind.Balanced,
            BasisFrameBottleneckKind.FrameCap,
            BasisFrameBottleneckKind.NoGpuTimer
        };

        // Order must match BasisPerformanceGpuSegment.
        [NoAutoStaticsCleanup] private static readonly string[] GpuLabels =
        {
            "settings.graphics.performanceBar.segment.shadows",
            "settings.graphics.performanceBar.segment.opaque",
            "settings.graphics.performanceBar.segment.gi",
            "settings.graphics.performanceBar.segment.reflections",
            "settings.graphics.performanceBar.segment.rtao",
            "settings.graphics.performanceBar.segment.transparent",
            "settings.graphics.performanceBar.segment.other",
        };

        // Order must match BasisPerformanceCpuSegment.
        [NoAutoStaticsCleanup] private static readonly string[] CpuLabels =
        {
            "settings.graphics.performanceBar.segment.eventDriver",
            "settings.graphics.performanceBar.segment.ik",
            "settings.graphics.performanceBar.segment.movement",
            "settings.graphics.performanceBar.segment.avatarLoad",
            "settings.graphics.performanceBar.segment.networking",
            "settings.graphics.performanceBar.segment.jiggle",
            "settings.graphics.performanceBar.segment.voice",
            "settings.graphics.performanceBar.segment.renderDispatch",
            "settings.graphics.performanceBar.segment.other",
        };

        // Order must match BasisContentScriptKind.
        [NoAutoStaticsCleanup] private static readonly string[] ScriptKindLabels =
        {
            "settings.developer.cilboxProfiler.source.world",
            "settings.developer.cilboxProfiler.source.prop",
            "settings.developer.cilboxProfiler.source.avatar",
        };

        private static readonly HashSet<string> _open = new HashSet<string>();

        private static PanelSectionToggle _toggle;
        private static PanelElementDescriptor _group;
        private static PanelElementDescriptor _held;
        private static PanelElementDescriptor _table;
        private static RectTransform _container;
        private static BasisPanelTint.Handle _tint;
        private static BasisSettingLinkList _links;
        private static BasisFrameCostSide _linked = BasisFrameCostSide.None;
        private static readonly List<BasisSettingLinkList.Target> _targets = new List<BasisSettingLinkList.Target>();
        private static TextMeshProUGUI _note;

        private static RectTransform _rows;
        private static BasisPerformanceRow _main;
        private static BasisPerformanceRow _render;
        private static BasisPerformanceRow _wait;
        private static BasisPerformanceRow _gpu;
        private static BasisPerformanceRow _scripts;
        [NoAutoStaticsCleanup] private static readonly BasisPerformanceRow[] _cpuParts = new BasisPerformanceRow[BasisPerformanceBarData.CpuSegmentCount];
        [NoAutoStaticsCleanup] private static readonly BasisPerformanceRow[] _gpuParts = new BasisPerformanceRow[BasisPerformanceBarData.GpuSegmentCount];
        private static readonly Dictionary<BasisPerformanceBarData.MarkerRow, BasisPerformanceRow> _markers = new Dictionary<BasisPerformanceBarData.MarkerRow, BasisPerformanceRow>();
        private static readonly Dictionary<BasisContentScriptTimes.Entry, ScriptRow> _scriptRows = new Dictionary<BasisContentScriptTimes.Entry, ScriptRow>();
        private static readonly List<BasisContentScriptTimes.Entry> _scriptScratch = new List<BasisContentScriptTimes.Entry>(16);
        private static readonly List<BasisContentScriptTimes.Entry> _goneScripts = new List<BasisContentScriptTimes.Entry>(16);

        private static bool _developer;
        private static bool _builtParts;
        private static bool _builtDetailed;
        private static bool _measuringParts;
        private static bool _rowsStale;
        private static bool _renderThread;
        private static float _refreshAt;
        private static int _refreshCount;
        private static bool _subscribed;
        private static bool _layoutFrozen;
        private static BasisFrameBottleneckKind _shownKind = UnsetKind;
        private static BasisFrameBottleneckKind _pendingKind = UnsetKind;
        private static int _pendingHolds;

        public static BasisFrameBottleneckKind Verdict =>
            _shownKind == UnsetKind ? BasisFrameBottleneckKind.Measuring : _shownKind;

        internal static BasisPerformanceRow MainRow => _main;
        internal static BasisPerformanceRow RenderRow => _render;
        internal static BasisPerformanceRow WaitRow => _wait;
        internal static BasisPerformanceRow GpuRow => _gpu;
        internal static PanelElementDescriptor HeldCard => _held;
        internal static BasisSettingLinkList Links => _links;
        internal static BasisPerformanceRow GpuPart(BasisPerformanceGpuSegment segment) => _gpuParts[(int)segment];
        internal static BasisPerformanceRow CpuPart(BasisPerformanceCpuSegment segment) => _cpuParts[(int)segment];
        internal static bool Subscribed => _subscribed;
        internal static bool MeasuringParts => _measuringParts;

        private struct ScriptRow
        {
            public BasisPerformanceRow Row;
            public int Copies;
        }

        private sealed class Visibility : MonoBehaviour
        {
            private void OnEnable() => Subscribe(gameObject);

            private void OnDisable()
            {
                if (_group == null || ReferenceEquals(_group.gameObject, gameObject))
                {
                    Unsubscribe();
                }
            }
        }

        public static void BuildFrameBottleneckGroup(RectTransform container, PanelElementDescriptor descriptor)
        {
            // Per-pass and per-marker timings ride Unity's Sampler/Recorder/ProfilerMarker APIs, which are
            // stripped/disabled outside the Editor and Development Builds: a release build would show and export
            // zeros. Debug.isDebugBuild covers exactly the builds they work in; the breakdown's parts are also
            // gated behind the Developer toggle (General tab).
            BuildSection(container, Debug.isDebugBuild, Debug.isDebugBuild && BasisSettingsDefaults.ShowDeveloperTab.RawValue);
        }

        internal static void BuildSection(RectTransform container, bool capture, bool developer)
        {
            // Collapsible so the page can stay short; the toggle's own header carries the verdict, so the
            // headline is visible even while collapsed.
            PanelSectionToggle toggle = PanelSectionToggle.CreateNewEntry(container);
            toggle.SetTitle(BasisLocalization.Get("settings.graphics.performanceBar.title"));

            PanelElementDescriptor group = PanelElementDescriptor.CreateNew(
                PanelElementDescriptor.ElementStyles.Group, container);
            HideHeader(group);
            // The section's older name stays in the tooltip, where the page's search finds it.
            group.SetTooltip(BasisLocalization.Get("settings.graphics.bottleneck.title") + ": " + BasisLocalization.Get("settings.graphics.bottleneck.tooltip"));
            toggle.RegisterContentContainer(group);

            PanelElementDescriptor held = PanelElementDescriptor.CreateNew(
                PanelElementDescriptor.ElementStyles.Group, group.ContentParent);
            held.DisableRichText();
            held.SetTitle(BasisLocalization.Get("settings.graphics.bottleneck.measuring"));
            held.SetDescription(string.Empty);
            if (held.HasTitle)
            {
                TextMeshProUGUI title = held.TitleLabel;
                title.fontSizeMax = title.fontSize;
                title.fontSizeMin = title.fontSize * TitleMinFontShare;
                title.enableAutoSizing = true;
                title.textWrappingMode = TextWrappingModes.NoWrap;
            }

            _links = BasisSettingLinkList.Create(group.ContentParent, held.DescriptionLabel, SettingsProviderBottleneckLinks.Listed, RebuildLayout);
            _linked = BasisFrameCostSide.None;

            PanelElementDescriptor table = PanelElementDescriptor.CreateNew(
                PanelElementDescriptor.ElementStyles.Group, group.ContentParent);
            HideHeader(table);

            if (capture)
            {
                PanelButton captureButton = PanelButton.CreateNew(group.ContentParent);
                captureButton.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.bottleneck.renderPassCapture"));
                captureButton.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.bottleneck.renderPassCapture.tooltip"));
                captureButton.OnClicked += () => BasisRenderProfileHistory.CaptureToDisk("settings-panel");
            }

            if (developer)
            {
                PanelToggle toggleShow = PanelToggle.CreateNewEntry(group.ContentParent);
                toggleShow.AssignBinding(BasisSettingsDefaults.ShowPerformanceBar);
                toggleShow.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.performanceBar.enable"));
                toggleShow.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.performanceBar.enable.tooltip"));

                PanelToggle toggleDetailed = PanelToggle.CreateNewEntry(group.ContentParent);
                toggleDetailed.AssignBinding(BasisSettingsDefaults.PerformanceBarDetailed);
                toggleDetailed.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.performanceBar.detailed"));
                toggleDetailed.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.performanceBar.detailed.tooltip"));
            }

            group.IsolateAsCanvas();

            Attach(toggle, group, held, table, container, developer);
            group.OnInstanceReleased += () => Detach(group);
            group.gameObject.AddComponent<Visibility>();

            PanelSectionToggleHelpers.FinalizeCollapsibleGroup(toggle, group, false,
                _ => PanelElementDescriptor.RebuildLayoutChain(group.ContentParent, container));
        }

        private static void HideHeader(PanelElementDescriptor card)
        {
            if (card.Header != null)
            {
                card.Header.gameObject.SetActive(false);
            }
        }

        private static void Attach(
            PanelSectionToggle toggle,
            PanelElementDescriptor group,
            PanelElementDescriptor held,
            PanelElementDescriptor table,
            RectTransform container,
            bool developer)
        {
            Unsubscribe();
            _toggle = toggle;
            _group = group;
            _held = held;
            _table = table;
            _container = container;
            _developer = developer;

            _tint = BasisPanelTint.Capture(held);
            _refreshCount = 0;
            _layoutFrozen = false;
            _renderThread = false;
            _shownKind = UnsetKind;
            _pendingKind = UnsetKind;
            _pendingHolds = 0;

            BasisFrameBottleneck.Reset();
            BuildRows();
            Refresh();
        }

        private static void Detach(PanelElementDescriptor group)
        {
            if (!ReferenceEquals(_group, group))
            {
                return;
            }

            Unsubscribe();
            ForgetRows();

            _toggle = null;
            _group = null;
            _held = null;
            _table = null;
            _container = null;
            _tint = null;
            _links = null;
        }

        private static void Subscribe(GameObject section)
        {
            if (_subscribed || _group == null || !ReferenceEquals(_group.gameObject, section))
            {
                return;
            }

            BasisFrameClock.OnTick += OnTick;
            BasisFrameClock.AddRequest();
            _subscribed = true;
            _refreshAt = Time.unscaledTime + FirstRefreshSeconds;
            MeasureParts();
            ShowLinks();
        }

        private static void Unsubscribe()
        {
            if (!_subscribed)
            {
                return;
            }

            BasisFrameClock.OnTick -= OnTick;
            BasisFrameClock.RemoveRequest();
            _subscribed = false;
            MeasureParts();
        }

        private static bool WantsParts => _developer && BasisSettingsDefaults.ShowPerformanceBar.RawValue;

        private static void MeasureParts()
        {
            bool measure = _subscribed && WantsParts;
            if (measure == _measuringParts)
            {
                return;
            }

            _measuringParts = measure;
            if (measure)
            {
                BasisPerformanceBarData.AddSubscriber();
            }
            else
            {
                BasisPerformanceBarData.RemoveSubscriber();
                // The recorders go with the last subscriber, and the marker rows with them.
                _rowsStale = _markers.Count > 0;
            }
        }

        private static void OnTick()
        {
            if (_group == null)
            {
                Unsubscribe();
                return;
            }

            if (_measuringParts)
            {
                BasisPerformanceBarData.Sample();
            }
            else
            {
                BasisFrameBottleneck.Sample();
            }

            if (Time.unscaledTime < _refreshAt)
            {
                return;
            }

            _refreshAt = Time.unscaledTime + RefreshSeconds;
            Refresh();
        }

        private static void Refresh()
        {
            if (_group == null)
            {
                return;
            }

            if (_rowsStale || _builtParts != WantsParts || (_builtParts && _builtDetailed != BasisSettingsDefaults.PerformanceBarDetailed.RawValue))
            {
                BuildRows();
                MeasureParts();
                RebuildLayout();
            }

            ShowReading(BasisFrameBottleneck.Read(_shownKind));
        }

        internal static void ShowReading(BasisFrameBottleneckReading reading)
        {
            _refreshCount++;
            bool renderThread = reading.RenderThreadMs > reading.CpuBusyMs;
            if (ShouldCommitVerdict(reading.Kind))
            {
                _renderThread = renderThread;
                _shownKind = reading.Kind;
                _toggle.SetTitle(TitleFor(reading.Kind));
                _held.SetDescription(reading.Kind == BasisFrameBottleneckKind.Measuring ? string.Empty : AdviceFor(reading.Kind));
                ApplyTint(reading.Kind);
                MarkRows();
                SettingsProviderBottleneckHints.Show(reading.Kind);
                ShowLinks();
                RebuildLayout();
            }
            else if (renderThread != _renderThread && _refreshCount % RefreshesBeforeVerdictChange == 0)
            {
                _renderThread = renderThread;
                MarkRows();
            }

            _held.SetTitle(HeldFor(_shownKind, _renderThread, reading));
            ShowRows(reading);

            if (_shownKind == BasisFrameBottleneckKind.Measuring || _layoutFrozen || !_group.gameObject.activeInHierarchy || _refreshCount < RefreshesBeforeFreeze)
            {
                return;
            }

            _layoutFrozen = true;
            FreezeHeldLayout();
            RebuildLayout();
        }

        private static void ShowLinks()
        {
            BasisFrameCostSide side = SettingsProviderBottleneckHints.SideFor(Verdict);
            SettingsProviderBottleneckLinks.Link[] links = SettingsProviderBottleneckLinks.For(side);
            _targets.Clear();
            for (int index = 0; index < links.Length; index++)
            {
                if (SettingsProviderBottleneckLinks.TryFind(links[index], _container, out BasisSettingLinkList.Target target))
                {
                    _targets.Add(target);
                }
            }
            _links.Show(_targets, side == _linked);
            _targets.Clear();
            _linked = side;
            LinkParts();
        }

        // The setting a row's cost belongs to, named on it while its side is the one that limits.
        private static void LinkParts()
        {
            if (_builtParts)
            {
                LinkParts(_cpuParts, SettingsProviderBottleneckLinks.CpuParts, BasisFrameCostSide.Cpu);
                LinkParts(_gpuParts, SettingsProviderBottleneckLinks.GpuParts, BasisFrameCostSide.Gpu);
            }
        }

        private static void LinkParts(BasisPerformanceRow[] rows, SettingsProviderBottleneckLinks.Link[] links, BasisFrameCostSide side)
        {
            for (int index = 0; index < rows.Length; index++)
            {
                if (side == _linked && links[index] != null && SettingsProviderBottleneckLinks.TryFind(links[index], _container, out BasisSettingLinkList.Target target))
                {
                    rows[index].ShowLink(target.Name == rows[index].Text ? BasisLocalization.Get("settings.title") : target.Name, target.Path, target.Go);
                }
                else
                {
                    rows[index].HideLink();
                }
            }
        }

        private static void ShowRows(BasisFrameBottleneckReading reading)
        {
            float scale = BasisPerformanceRow.ScaleMs(reading.TargetMs, reading.FrameMs);
            _main.Show((float)reading.CpuBusyMs, scale);
            _render.Show((float)reading.RenderThreadMs, scale);
            _wait.Show((float)reading.PresentWaitMs, scale);
            if (reading.HasGpuTiming)
            {
                _gpu.Show((float)reading.GpuMs, scale);
            }
            else
            {
                _gpu.ShowUnknown();
            }

            bool noted = _shownKind == BasisFrameBottleneckKind.NoGpuTimer;
            if (_note.gameObject.activeSelf != noted)
            {
                _note.gameObject.SetActive(noted);
                RebuildLayout();
            }

            if (_builtParts && _measuringParts)
            {
                ShowParts(scale);
            }
        }

        private static void ShowParts(float scale)
        {
            for (int i = 0; i < _cpuParts.Length; i++)
            {
                _cpuParts[i].Show(BasisPerformanceBarData.CpuMs[i], scale);
            }

            for (int i = 0; i < _gpuParts.Length; i++)
            {
                _gpuParts[i].Show(BasisPerformanceBarData.GpuMs[i], scale);
            }

            bool grown = ShowScripts(scale);
            if (_builtDetailed)
            {
                grown |= ShowMarkers(scale);
            }

            if (grown)
            {
                RebuildLayout();
            }
        }

        private static bool ShowScripts(float scale)
        {
            bool changed = false;
            float total = 0f;
            BasisPerformanceBarData.Scripts.Costliest(true, _scriptScratch);
            for (int i = 0; i < _scriptScratch.Count; i++)
            {
                BasisContentScriptTimes.Entry entry = _scriptScratch[i];
                total += entry.SmoothedMs;
                if (!_scriptRows.TryGetValue(entry, out ScriptRow shown))
                {
                    if (!_builtDetailed && (entry.SmoothedMs < BasisContentScriptTimes.ShortMinimumMs || _scriptRows.Count >= BasisContentScriptTimes.ShortCount))
                    {
                        continue;
                    }

                    if (_scripts == null)
                    {
                        _scripts = Part(_main, "main", BasisLocalization.Get("settings.graphics.performanceBar.scripts").TrimEnd(':', '\uff1a', ' '), 1);
                    }

                    shown = new ScriptRow { Row = Part(_scripts, "scripts", ScriptName(entry), 2), Copies = entry.Copies };
                    _scriptRows[entry] = shown;
                    changed = true;
                }
                else if (shown.Copies != entry.Copies)
                {
                    shown.Row.SetText(ScriptName(entry));
                    shown.Copies = entry.Copies;
                    _scriptRows[entry] = shown;
                }

                shown.Row.Show(entry.SmoothedMs, scale);
            }

            _goneScripts.Clear();
            foreach (BasisContentScriptTimes.Entry entry in _scriptRows.Keys)
            {
                if (!_scriptScratch.Contains(entry))
                {
                    _goneScripts.Add(entry);
                }
            }

            for (int i = 0; i < _goneScripts.Count; i++)
            {
                Discard(_scriptRows[_goneScripts[i]].Row.gameObject);
                _scriptRows.Remove(_goneScripts[i]);
                changed = true;
            }

            _goneScripts.Clear();
            _scriptScratch.Clear();
            if (_scripts != null)
            {
                _scripts.Show(total, scale);
            }

            return changed;
        }

        private static string ScriptName(BasisContentScriptTimes.Entry entry)
        {
            string text = BasisLocalization.Get(ScriptKindLabels[(int)entry.Kind]);
            if (entry.Name.Length > 0)
            {
                text += " " + entry.Name;
            }

            return entry.Copies > 1 ? text + " \u00d7" + entry.Copies : text;
        }

        // Raw marker names on purpose: this is the "show me exactly what" view.
        private static bool ShowMarkers(float scale)
        {
            bool changed = false;
            IReadOnlyList<BasisPerformanceBarData.MarkerRow> markers = BasisPerformanceBarData.CpuRows;
            for (int i = 0; i < markers.Count; i++)
            {
                BasisPerformanceBarData.MarkerRow marker = markers[i];
                if (!_markers.TryGetValue(marker, out BasisPerformanceRow row))
                {
                    int segment = (int)marker.Segment;
                    row = Part(_cpuParts[segment], CpuLabels[segment], marker.Name, 2);
                    _markers[marker] = row;
                    changed = true;
                }

                row.Show(marker.SmoothedMs, scale);
            }

            return changed;
        }

        private static void BuildRows()
        {
            ForgetRows();
            _rowsStale = false;
            _builtParts = WantsParts;
            _builtDetailed = BasisSettingsDefaults.PerformanceBarDetailed.RawValue;
            if (_rows != null)
            {
                Discard(_rows.gameObject);
            }

            _rows = BasisPerformanceRow.CreateTable(_table.ContentParent);
            _main = Top("settings.graphics.performance.mainThread");
            _render = Top("settings.graphics.performance.renderThread");
            _wait = Top("settings.graphics.performance.waiting");
            _gpu = Top("settings.graphics.bottleneck.gpu");
            _note = CreateNote(_rows);

            if (_builtParts)
            {
                BuildParts(_main, "main", CpuLabels, _cpuParts);
                BuildParts(_gpu, "gpu", GpuLabels, _gpuParts);
                LinkParts();
            }

            MarkRows();
        }

        private static void ForgetRows()
        {
            _markers.Clear();
            _scriptRows.Clear();
            _scripts = null;
            _main = null;
            _render = null;
            _wait = null;
            _gpu = null;
            _note = null;
            Array.Clear(_cpuParts, 0, _cpuParts.Length);
            Array.Clear(_gpuParts, 0, _gpuParts.Length);
        }

        private static BasisPerformanceRow Top(string key) =>
            BasisPerformanceRow.Create(_rows, _table.DescriptionLabel, BasisLocalization.Get(key), 0);

        private static void BuildParts(BasisPerformanceRow parent, string name, string[] labels, BasisPerformanceRow[] rows)
        {
            for (int i = 0; i < rows.Length; i++)
            {
                rows[i] = Part(parent, name, BasisLocalization.Get(labels[i]), 1);
            }
        }

        private static BasisPerformanceRow Part(BasisPerformanceRow parent, string parentName, string text, int depth)
        {
            RectTransform parts = parent.Foldable(_open.Contains(parentName), open =>
            {
                if (open)
                {
                    _open.Add(parentName);
                }
                else
                {
                    _open.Remove(parentName);
                }

                RebuildLayout();
            });
            return BasisPerformanceRow.Create(parts, _table.DescriptionLabel, text, depth);
        }

        private static TextMeshProUGUI CreateNote(RectTransform parent)
        {
            GameObject created = new GameObject("Note", typeof(RectTransform));
            created.layer = parent.gameObject.layer;
            created.transform.SetParent(parent, false);
            TextMeshProUGUI note = created.AddComponent<TextMeshProUGUI>();
            TextMeshProUGUI reference = _table.DescriptionLabel;
            if (reference != null)
            {
                note.font = reference.font;
                note.fontSharedMaterial = reference.fontSharedMaterial;
                note.fontSize = reference.fontSize;
                note.color = reference.color;
            }

            note.richText = false;
            note.raycastTarget = false;
            note.textWrappingMode = TextWrappingModes.Normal;
            note.text = BasisLocalization.Get("settings.graphics.bottleneck.gpu") + ": " + BasisLocalization.Get("settings.graphics.bottleneck.gpu.unavailable");
            created.SetActive(false);
            return note;
        }

        private static void Discard(GameObject discarded)
        {
            discarded.SetActive(false);
            if (Application.isPlaying)
            {
                UnityEngine.Object.Destroy(discarded);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(discarded);
            }
        }

        private static void RebuildLayout()
        {
            if (_rows != null && _rows.gameObject.activeInHierarchy)
            {
                PanelElementDescriptor.RebuildLayoutChain(_rows, _container);
            }
        }

        private static void MarkRows()
        {
            BasisFrameBottleneckKind kind = Verdict;
            BasisPanelSeverity severity = SeverityFor(kind);
            bool cpu = kind == BasisFrameBottleneckKind.Cpu || kind == BasisFrameBottleneckKind.Balanced;
            _main.Mark(cpu && !_renderThread ? severity : BasisPanelSeverity.None);
            _render.Mark(cpu && _renderThread ? severity : BasisPanelSeverity.None);
            _wait.Mark(kind == BasisFrameBottleneckKind.FrameCap ? severity : BasisPanelSeverity.None);
            _gpu.Mark(kind == BasisFrameBottleneckKind.Gpu || kind == BasisFrameBottleneckKind.Balanced ? severity : BasisPanelSeverity.None);
        }

        internal static string HeldFor(BasisFrameBottleneckKind kind, bool renderThread, BasisFrameBottleneckReading reading)
        {
            string held = BasisLocalization.Get(HeldKeyFor(kind, renderThread));
            if (kind == BasisFrameBottleneckKind.Measuring || reading.FrameMs <= 0.0)
            {
                return held;
            }

            double fps = 1000.0 / reading.FrameMs;
            return held + ":  " + (reading.TargetMs > 0.0
                ? BasisLocalization.Get("settings.graphics.bottleneck.frame.capped", reading.FrameMs, fps, 1000.0 / reading.TargetMs)
                : BasisLocalization.Get("settings.graphics.bottleneck.frame.value", reading.FrameMs, fps));
        }

        internal static string HeldKeyFor(BasisFrameBottleneckKind kind, bool renderThread)
        {
            switch (kind)
            {
                case BasisFrameBottleneckKind.Cpu:
                    return renderThread ? "settings.graphics.performance.held.renderThread" : "settings.graphics.performance.held.mainThread";
                case BasisFrameBottleneckKind.Gpu: return "settings.graphics.performance.held.gpu";
                case BasisFrameBottleneckKind.Balanced: return "settings.graphics.performance.held.balanced";
                case BasisFrameBottleneckKind.FrameCap: return "settings.graphics.performance.held.frameLimit";
                case BasisFrameBottleneckKind.NoGpuTimer: return "settings.graphics.performance.held.unknown";
                default: return "settings.graphics.bottleneck.measuring";
            }
        }

        private static bool ShouldCommitVerdict(BasisFrameBottleneckKind kind)
        {
            if (kind == _shownKind)
            {
                _pendingKind = UnsetKind;
                _pendingHolds = 0;
                return false;
            }

            if (_shownKind == UnsetKind || _shownKind == BasisFrameBottleneckKind.Measuring)
            {
                _pendingKind = UnsetKind;
                _pendingHolds = 0;
                return true;
            }

            if (_pendingKind != kind)
            {
                _pendingKind = kind;
                _pendingHolds = 1;
                return false;
            }

            if (++_pendingHolds < RefreshesBeforeVerdictChange)
            {
                return false;
            }

            _pendingKind = UnsetKind;
            _pendingHolds = 0;
            return true;
        }

        // The sentence is one line; only the advice needs a tallest-candidate freeze to stop the card
        // resizing as the verdict changes.
        private static void FreezeHeldLayout()
        {
            string description = _held.Description;
            _held.SetDescription(TallestAdvice(_held.HasDescription ? _held.DescriptionLabel : null));
            _held.FreezeLayoutSize();
            _held.SetDescription(description);
        }

        private static string TallestAdvice(TextMeshProUGUI label)
        {
            string tallest = AdviceFor(AllKinds[0]);
            float width = label != null ? label.rectTransform.rect.width : 0f;
            float best = width > 0f ? label.GetPreferredValues(tallest, width, 0f).y : tallest.Length;

            for (int index = 1; index < AllKinds.Length; index++)
            {
                string candidate = AdviceFor(AllKinds[index]);
                float height = width > 0f ? label.GetPreferredValues(candidate, width, 0f).y : candidate.Length;
                if (height > best)
                {
                    best = height;
                    tallest = candidate;
                }
            }

            return tallest;
        }

        private static string TitleFor(BasisFrameBottleneckKind kind)
        {
            string baseTitle = BasisLocalization.Get("settings.graphics.performanceBar.title");
            switch (kind)
            {
                case BasisFrameBottleneckKind.Cpu:
                case BasisFrameBottleneckKind.Gpu:
                case BasisFrameBottleneckKind.Balanced:
                case BasisFrameBottleneckKind.FrameCap:
                case BasisFrameBottleneckKind.NoGpuTimer:
                    return BasisLocalization.Get("settings.graphics.bottleneck.title.verdict",
                        baseTitle, BasisLocalization.Get(VerdictKeyFor(kind)));
                default:
                    return baseTitle;
            }
        }

        private static string VerdictKeyFor(BasisFrameBottleneckKind kind)
        {
            switch (kind)
            {
                case BasisFrameBottleneckKind.Cpu: return "settings.graphics.bottleneck.verdict.cpu";
                case BasisFrameBottleneckKind.Gpu: return "settings.graphics.bottleneck.verdict.gpu";
                case BasisFrameBottleneckKind.Balanced: return "settings.graphics.bottleneck.verdict.balanced";
                case BasisFrameBottleneckKind.FrameCap: return "settings.graphics.bottleneck.verdict.frameCap";
                case BasisFrameBottleneckKind.NoGpuTimer: return "settings.graphics.bottleneck.verdict.noGpuTimer";
                default: return "settings.graphics.bottleneck.verdict.measuring";
            }
        }

        private static string AdviceFor(BasisFrameBottleneckKind kind)
        {
            string advice = BasisLocalization.Get(AdviceKeyFor(kind));
            if (SettingsProviderBottleneckHints.SideFor(kind) == BasisFrameCostSide.None)
            {
                return advice;
            }

            return advice + " " + BasisLocalization.Get("settings.graphics.bottleneck.advice.highlight");
        }

        private static string AdviceKeyFor(BasisFrameBottleneckKind kind)
        {
            switch (kind)
            {
                case BasisFrameBottleneckKind.Cpu: return "settings.graphics.bottleneck.advice.cpu";
                case BasisFrameBottleneckKind.Gpu: return "settings.graphics.bottleneck.advice.gpu";
                case BasisFrameBottleneckKind.Balanced: return "settings.graphics.bottleneck.advice.balanced";
                case BasisFrameBottleneckKind.FrameCap: return "settings.graphics.bottleneck.advice.frameCap";
                case BasisFrameBottleneckKind.NoGpuTimer: return "settings.graphics.bottleneck.advice.noGpuTimer";
                default: return "settings.graphics.bottleneck.measuring";
            }
        }

        private static void ApplyTint(BasisFrameBottleneckKind kind)
        {
            BasisPanelTint.Apply(_tint, SeverityFor(kind));
        }

        private static BasisPanelSeverity SeverityFor(BasisFrameBottleneckKind kind)
        {
            switch (kind)
            {
                case BasisFrameBottleneckKind.FrameCap: return BasisPanelSeverity.Calm;
                case BasisFrameBottleneckKind.Balanced: return BasisPanelSeverity.Caution;
                case BasisFrameBottleneckKind.Cpu:
                case BasisFrameBottleneckKind.Gpu: return BasisPanelSeverity.Hot;
                default: return BasisPanelSeverity.None;
            }
        }
    }
}
