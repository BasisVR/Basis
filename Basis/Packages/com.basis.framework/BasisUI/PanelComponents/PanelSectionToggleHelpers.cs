using Unity.Scripting.LifecycleManagement;
using System;
using System.Collections;
using System.Collections.Generic;
using Basis.Scripts.Drivers;
using UnityEngine;
using UnityEngine.UI;

namespace Basis.BasisUI
{
    [AutoStaticsCleanup]
    public static partial class PanelSectionToggleHelpers
    {
        /// <summary>
        /// Creates a titled content group for a section toggle and registers it for divider ownership.
        /// Callers should add child controls while the returned group is still active, then finalize it.
        /// </summary>
        public static PanelElementDescriptor CreateCollapsibleContentGroup(
            PanelSectionToggle sectionToggle,
            RectTransform parent,
            string title,
            bool showGroupTitle = true)
        {
            sectionToggle.SetTitle(title);

            PanelElementDescriptor group = PanelElementDescriptor.CreateNew(
                PanelElementDescriptor.ElementStyles.Group,
                parent);
            if (showGroupTitle)
            {
                group.SetTitle(title);
            }
            else if (group.Header != null)
            {
                group.Header.gameObject.SetActive(false);
            }

            sectionToggle.RegisterContentContainer(group);
            return group;
        }

        /// <summary>
        /// Applies the initial expanded state and wires a section toggle to show or hide its content group.
        /// The optional callback is for parent layout rebuilds or other caller-specific side effects.
        /// </summary>
        public static void FinalizeCollapsibleGroup(
            PanelSectionToggle sectionToggle,
            PanelElementDescriptor group,
            bool defaultOpen,
            Action<bool> onExpandedChanged = null)
        {
            if (sectionToggle == null || group == null)
            {
                return;
            }

            string stateKey = ResolveSectionKey(sectionToggle);
            bool effectiveOpen = stateKey != null ? BasisMenuStateMemory.GetSection(stateKey, defaultOpen) : defaultOpen;

            group.gameObject.SetActive(effectiveOpen);
            sectionToggle.SetExpandedWithoutNotify(effectiveOpen);
            if (effectiveOpen && !LeaveOpenRows)
            {
                sectionToggle.BuildDeferredContent();
            }
            sectionToggle.OnExpandedChanged += visible =>
            {
                group.gameObject.SetActive(visible);
                if (stateKey != null)
                {
                    BasisMenuStateMemory.SetSection(stateKey, visible);
                }
                onExpandedChanged?.Invoke(visible);
            };
        }

        // ---- Rows made on first need -----------------------------------------------------------

        private const int FirstRows = 8, RowsPerFrame = 2;

        private sealed class RowBuild
        {
            public PanelSectionToggle Section;
            public PanelElementDescriptor Group;
            public Func<RectTransform, IEnumerator> Rows;
            public IEnumerator Steps;
            public Action Build;
            public int Start;
            public bool HasReset, Finish;
        }

        /// <summary>While set, a section that starts open keeps its rows for later too, for a page nobody looks at yet. <see cref="BuildOpenRows"/> makes them.</summary>
        internal static bool LeaveOpenRows;

        private static readonly List<RowBuild> _unfinished = new();
        private static bool _ticking;

        /// <summary>
        /// Leaves the rows of a section's own group unmade until the section opens, or search, a reset or a
        /// shared link needs them. They are made once and then kept. The rows go into the transform handed to
        /// <paramref name="build"/>, which must not hold sections of its own: those would not be remembered.
        /// Call before <see cref="FinalizeCollapsibleGroup"/>. <paramref name="cost"/> is what the bottleneck
        /// readout may point the closed header at.
        /// </summary>
        public static void DeferRows(PanelSectionToggle section, PanelElementDescriptor group, Action<RectTransform> build,
            bool hasReset = true, BasisFrameCostSide cost = BasisFrameCostSide.None)
        {
            DeferLongRows(section, group, content => AllAtOnce(build, content), hasReset, cost);
        }

        /// <summary>
        /// The same for a section longer than the page is high. <paramref name="rows"/> yields after each row:
        /// opening makes the first ones at once, which fills the page, and the rest over the next frames.
        /// </summary>
        public static void DeferLongRows(PanelSectionToggle section, PanelElementDescriptor group, Func<RectTransform, IEnumerator> rows,
            bool hasReset = true, BasisFrameCostSide cost = BasisFrameCostSide.None)
        {
            RowBuild build = new RowBuild { Section = section, Group = group, Rows = rows, HasReset = hasReset };
            build.Build = () => MakeRows(build);
            section.DeferredCost = cost;
            section.DeferContent(build.Build, hasReset);
        }

        private static IEnumerator AllAtOnce(Action<RectTransform> build, RectTransform content)
        {
            build(content);
            yield break;
        }

        private static void MakeRows(RowBuild build)
        {
            // A page being built with the section open needs its full height at once, to scroll back to where it was.
            bool first = build.Steps == null, finish = first ? !build.Section.Expanded || BasisMenuStateMemory.HasScope : build.Finish;
            int left = first ? FirstRows : RowsPerFrame;
            bool done = false;
            List<GameObject> raised = Raise(build.Group.transform);
            RectTransform content = build.Group.ContentParent;
            if (first)
            {
                build.Start = content.childCount;
            }
            try
            {
                build.Steps ??= build.Rows(content);
                while (!(done = !build.Steps.MoveNext()) && (finish || --left > 0))
                {
                }
            }
            catch
            {
                for (int Index = content.childCount - 1; Index >= build.Start; Index--)
                {
                    GameObject row = content.GetChild(Index).gameObject;
                    row.SetActive(false);
                    row.transform.SetParent(null, false);
                    UnityEngine.Object.Destroy(row);
                }
                build.Steps = null;
                throw;
            }
            finally
            {
                Lower(raised, build.Section.Expanded ? build.Group.gameObject : null);
            }

            if (!done)
            {
                build.Finish = true;
                build.Section.DeferContent(build.Build, build.HasReset);
                KeepBuilding(build);
            }
            if ((first || done) && build.Section.DeferredCost != BasisFrameCostSide.None)
            {
                SettingsProviderBottleneckHints.RowsMade(build.Section);
            }
        }

        /// <summary>Makes every row under <paramref name="root"/> that is still to be made, for a caller that looks at all of them. True when there were any.</summary>
        internal static bool BuildAllRows(Component root)
        {
            bool built = false, found = true;
            List<PanelSectionToggle> sections = new();
            List<GameObject> raised = null;
            try
            {
                while (found)
                {
                    found = false;
                    root.GetComponentsInChildren(true, sections);
                    for (int Index = 0; Index < sections.Count; Index++)
                    {
                        if (!sections[Index].HasDeferredContent)
                        {
                            continue;
                        }
                        raised ??= Raise(root.transform);
                        found |= sections[Index].BuildDeferredContent();
                    }
                    built |= found;
                }
            }
            finally
            {
                if (raised != null)
                {
                    Lower(raised, null);
                }
            }
            return built;
        }

        /// <summary>Makes the rows of the next section under <paramref name="root"/> that still has some to make. False when there is none.</summary>
        internal static bool BuildNextRows(Component root)
        {
            List<PanelSectionToggle> sections = new();
            root.GetComponentsInChildren(true, sections);
            for (int Index = 0; Index < sections.Count; Index++)
            {
                if (sections[Index].BuildDeferredContent())
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Makes all rows of the sections under <paramref name="root"/> that are open, for a page that was built with <see cref="LeaveOpenRows"/> and is shown now.</summary>
        internal static void BuildOpenRows(Component root)
        {
            List<PanelSectionToggle> sections = new();
            bool built = true;
            while (built)
            {
                built = false;
                root.GetComponentsInChildren(true, sections);
                for (int Index = 0; Index < sections.Count; Index++)
                {
                    while (sections[Index].Expanded && sections[Index].BuildDeferredContent())
                    {
                        built = true;
                    }
                }
            }
        }

        /// <summary>
        /// A row only starts up, and later hears of its release, when it is made under a parent that is switched
        /// on. A closed group and a page that is not shown are, for as long as that takes.
        /// </summary>
        private static List<GameObject> Raise(Transform node)
        {
            List<GameObject> raised = new();
            bool page = false;
            while (node != null && !page && !node.gameObject.activeInHierarchy)
            {
                page = node.TryGetComponent(out PanelTabPage _);
                if (!node.gameObject.activeSelf)
                {
                    node.gameObject.SetActive(true);
                    raised.Add(node.gameObject);
                }
                node = node.parent;
            }
            return raised;
        }

        private static void Lower(List<GameObject> raised, GameObject keep)
        {
            for (int Index = raised.Count - 1; Index >= 0; Index--)
            {
                if (raised[Index] != keep)
                {
                    raised[Index].SetActive(false);
                }
            }
        }

        private static void KeepBuilding(RowBuild build)
        {
            if (!_unfinished.Contains(build))
            {
                _unfinished.Add(build);
            }
            if (!_ticking)
            {
                _ticking = true;
                BasisFrameClock.AddRequest();
                BasisFrameClock.OnTick += MakeNextRows;
            }
        }

        private static void MakeNextRows()
        {
            for (int Index = 0; Index < _unfinished.Count; Index++)
            {
                RowBuild build = _unfinished[Index];
                // Closed half way, the section makes what is left when it opens again.
                if (build.Section == null || build.Group == null || !build.Section.HasDeferredContent || !build.Section.Expanded)
                {
                    _unfinished.RemoveAt(Index--);
                    continue;
                }
                if (!build.Group.gameObject.activeInHierarchy)
                {
                    continue;
                }

                build.Finish = false;
                bool made = build.Section.BuildDeferredContent();
                build.Finish = true;
                if (!made)
                {
                    _unfinished.RemoveAt(Index);
                }
                else
                {
                    ScrollRect scroll = build.Group.GetComponentInParent<ScrollRect>();
                    PanelElementDescriptor.RebuildLayoutChain(build.Group.ContentParent, scroll != null ? scroll.content : null);
                }
                break;
            }

            if (_unfinished.Count == 0)
            {
                _ticking = false;
                BasisFrameClock.OnTick -= MakeNextRows;
                BasisFrameClock.RemoveRequest();
            }
        }

        /// <summary>
        /// <see cref="CreateCollapsibleBoxedSection"/> with rows that are made on first need, see <see cref="DeferRows"/>.
        /// </summary>
        public static PanelSectionToggle CreateDeferredBoxedSection(
            RectTransform container,
            string title,
            Action<RectTransform> buildContent,
            Action<bool> onExpandedChanged = null,
            BasisFrameCostSide cost = BasisFrameCostSide.None)
        {
            return CreateDeferredLongSection(container, title, content => AllAtOnce(buildContent, content), onExpandedChanged, cost);
        }

        /// <summary>The same for a long section, see <see cref="DeferLongRows"/>.</summary>
        public static PanelSectionToggle CreateDeferredLongSection(
            RectTransform container,
            string title,
            Func<RectTransform, IEnumerator> rows,
            Action<bool> onExpandedChanged = null,
            BasisFrameCostSide cost = BasisFrameCostSide.None)
        {
            PanelSectionToggle section = PanelSectionToggle.CreateNewEntry(container);
            PanelElementDescriptor box = CreateCollapsibleContentGroup(section, container, title, false);
            DeferLongRows(section, box, rows, true, cost);
            FinalizeCollapsibleGroup(section, box, false, onExpandedChanged);
            return section;
        }

        /// <summary>
        /// Shows or hides a whole section — header, dividers and content — for a page that only
        /// offers it in some of its modes. Hiding leaves the open flag untouched, so the section
        /// comes back at whatever the user last left it at rather than being forced open.
        /// </summary>
        public static void SetSectionVisible(
            PanelSectionToggle sectionToggle,
            PanelElementDescriptor group,
            bool visible)
        {
            sectionToggle?.SetSectionVisible(visible);
            group?.SetActive(visible && (sectionToggle == null || sectionToggle.Expanded));
        }

        /// <summary>
        /// Builds a section whose rows are written straight to <paramref name="container"/> as usual,
        /// then lifted into a single card so every section carries exactly one panel background.
        /// Prefer this over <see cref="CreateCollapsibleFlatSection"/> unless the content already
        /// creates its own cards, in which case the flat variant avoids a doubled background.
        /// </summary>
        public static PanelSectionToggle CreateCollapsibleBoxedSection(
            RectTransform container,
            string title,
            Action buildContent,
            bool startExpanded = false,
            Action<bool> onExpandedChanged = null)
        {
            PanelSectionToggle sectionToggle = PanelSectionToggle.CreateNewEntry(container);
            sectionToggle.SetTitle(title);

            int start = container.childCount;
            buildContent?.Invoke();

            FinalizeBoxedSectionFromIndex(sectionToggle, container, start, startExpanded, onExpandedChanged);
            return sectionToggle;
        }

        /// <summary>
        /// Card-backed twin of <see cref="FinalizeFlatSectionFromIndex"/>: every child added at or after
        /// <paramref name="startIndex"/> is moved into one group box that becomes the section's content.
        /// </summary>
        public static PanelElementDescriptor FinalizeBoxedSectionFromIndex(
            PanelSectionToggle sectionToggle,
            RectTransform container,
            int startIndex,
            bool startExpanded,
            Action<bool> onExpandedChanged = null)
        {
            PanelElementDescriptor group = BuildSectionBox(container, startIndex);
            if (sectionToggle != null)
            {
                sectionToggle.RegisterContentContainer(group);
            }

            FinalizeCollapsibleGroup(sectionToggle, group, startExpanded, onExpandedChanged);
            return group;
        }

        /// <summary>
        /// Card-backed twin of <see cref="CreateLazyFlatSection"/>: the box and its rows are created on
        /// expand and destroyed on collapse.
        /// </summary>
        public static PanelSectionToggle CreateLazyBoxedSection(
            RectTransform container,
            string title,
            Action buildContent,
            bool startExpanded = false,
            Action<bool> onExpandedChanged = null)
        {
            PanelSectionToggle sectionToggle = PanelSectionToggle.CreateNewEntry(container);
            sectionToggle.SetTitle(title);

            string stateKey = ResolveSectionKey(sectionToggle);
            bool effectiveOpen = stateKey != null ? BasisMenuStateMemory.GetSection(stateKey, startExpanded) : startExpanded;

            PanelElementDescriptor box = null;

            void Populate()
            {
                int start = container.childCount;
                buildContent?.Invoke();

                box = BuildSectionBox(container, start);
                sectionToggle.RegisterContentContainer(box);
                MoveBesideHeader(sectionToggle, box.transform, 0);
            }

            void Clear()
            {
                if (box == null)
                {
                    return;
                }

                box.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(box.gameObject);
                box = null;
            }

            if (effectiveOpen)
            {
                Populate();
            }

            sectionToggle.SetExpandedWithoutNotify(effectiveOpen);
            sectionToggle.OnExpandedChanged += visible =>
            {
                Clear();
                if (visible)
                {
                    Populate();
                }

                if (stateKey != null)
                {
                    BasisMenuStateMemory.SetSection(stateKey, visible);
                }

                onExpandedChanged?.Invoke(visible);
            };

            return sectionToggle;
        }

        /// <summary>
        /// Settles a section after it expands, collapses or changes rows: rebuilds its open box, or for
        /// a flat section each row card under the header, innermost first, then every ancestor out to
        /// <paramref name="stopAt"/> (pass the tab page's content). Rebuilding the tab root instead is a
        /// no-op, and one pass on the page measures a card before the card has resized.
        /// </summary>
        public static void RebuildSectionLayout(PanelSectionToggle header, RectTransform stopAt)
        {
            if (header == null || !(header.transform.parent is RectTransform host))
            {
                return;
            }

            List<Transform> boxes = new List<Transform>(1);
            header.GetContentContainers(boxes);
            if (boxes.Count == 1 && boxes[0].gameObject.activeInHierarchy && boxes[0].TryGetComponent(out PanelElementDescriptor box))
            {
                PanelElementDescriptor.RebuildLayoutChain(box.ContentParent, stopAt);
                return;
            }

            if (boxes.Count > 1)
            {
                for (int i = 0; i < boxes.Count; i++)
                {
                    if (boxes[i].gameObject.activeInHierarchy && boxes[i].TryGetComponent(out PanelElementDescriptor rowDesc))
                    {
                        PanelElementDescriptor.RebuildLayoutChain(rowDesc.ContentParent, rowDesc.rectTransform);
                    }
                }
            }
            else
            {
                for (int i = header.transform.GetSiblingIndex() + 1; i < host.childCount; i++)
                {
                    Transform row = host.GetChild(i);
                    if (row.GetComponent<PanelSectionToggle>() != null)
                    {
                        break;
                    }

                    if (row.gameObject.activeInHierarchy && row.TryGetComponent(out PanelElementDescriptor rowDesc))
                    {
                        PanelElementDescriptor.RebuildLayoutChain(rowDesc.ContentParent, rowDesc.rectTransform);
                    }
                }
            }

            PanelElementDescriptor.RebuildLayoutChain(host, stopAt);
        }

        /// <summary>
        /// Appends a headerless group box to <paramref name="container"/>, moves every child from
        /// <paramref name="startIndex"/> onward into it, and drops the box back into their place.
        /// </summary>
        private static PanelElementDescriptor BuildSectionBox(RectTransform container, int startIndex)
        {
            PanelElementDescriptor group = PanelElementDescriptor.CreateNew(
                PanelElementDescriptor.ElementStyles.Group,
                container);

            if (group.Header != null)
            {
                group.Header.gameObject.SetActive(false);
            }

            if (startIndex < 0)
            {
                startIndex = 0;
            }

            int groupIndex = group.transform.GetSiblingIndex();
            if (startIndex < groupIndex)
            {
                RectTransform content = group.ContentParent;
                for (int i = startIndex; i < groupIndex; i++)
                {
                    _reparentBuffer.Add(container.GetChild(i));
                }

                for (int i = 0; i < _reparentBuffer.Count; i++)
                {
                    _reparentBuffer[i].SetParent(content, false);
                }

                _reparentBuffer.Clear();
            }
            else
            {
                // Nothing was built, so paint no card — an empty section stays invisible
                // rather than leaving a bare tinted box behind its header.
                group.SetBackgroundVisible(false);
            }

            group.transform.SetSiblingIndex(startIndex);
            return group;
        }

        private static readonly List<Transform> _reparentBuffer = new();

        /// <summary>
        /// Puts freshly built lazy content directly under its header. The builder writes rows to
        /// the container it was handed, but a lazy section nested inside a boxed one has had its
        /// header lifted into the outer card by the time it first opens, so the content is moved
        /// across to whatever parent the header lives in now. Left where the builder put it, it
        /// would land at the bottom of the page, outside the section it belongs to.
        /// </summary>
        private static void MoveBesideHeader(PanelSectionToggle sectionToggle, Transform content, int offset)
        {
            Transform host = sectionToggle.transform.parent;
            if (host != null && content.parent != host)
            {
                content.SetParent(host, false);
            }

            content.SetSiblingIndex(sectionToggle.transform.GetSiblingIndex() + 1 + offset);
        }

        /// <summary>
        /// Builds a section whose collapsible content is added directly under the bar (no
        /// nested group box). The toggle title is the section header; every child added to
        /// <paramref name="container"/> by <paramref name="buildContent"/> collapses with it.
        /// For sections with conditional sub-visibility, re-apply it inside
        /// <paramref name="onExpandedChanged"/> (guard on the visible flag).
        /// </summary>
        public static PanelSectionToggle CreateCollapsibleFlatSection(
            RectTransform container,
            string title,
            Action buildContent,
            bool startExpanded = false,
            Action<bool> onExpandedChanged = null)
        {
            PanelSectionToggle sectionToggle = PanelSectionToggle.CreateNewEntry(container);
            sectionToggle.SetTitle(title);

            int start = container.childCount;
            buildContent?.Invoke();

            int count = container.childCount - start;
            Component[] contents = new Component[count < 0 ? 0 : count];
            for (int i = 0; i < contents.Length; i++)
            {
                contents[i] = container.GetChild(start + i);
            }

            FinalizeCollapsibleContents(sectionToggle, startExpanded, onExpandedChanged, contents);
            return sectionToggle;
        }

        /// <summary>
        /// Builds a flat section whose content is created when it expands and destroyed when it
        /// collapses, so nothing is paid for a section the user never opens and the rows re-read
        /// live state every time it is reopened. Use this instead of
        /// <see cref="CreateCollapsibleFlatSection"/> for sections that are expensive to build or
        /// that snapshot runtime data. <paramref name="buildContent"/> adds its rows to
        /// <paramref name="container"/> as usual; they are moved directly beneath the header.
        /// </summary>
        public static PanelSectionToggle CreateLazyFlatSection(
            RectTransform container,
            string title,
            Action buildContent,
            bool startExpanded = false,
            Action<bool> onExpandedChanged = null)
        {
            PanelSectionToggle sectionToggle = PanelSectionToggle.CreateNewEntry(container);
            sectionToggle.SetTitle(title);

            string stateKey = ResolveSectionKey(sectionToggle);
            bool effectiveOpen = stateKey != null ? BasisMenuStateMemory.GetSection(stateKey, startExpanded) : startExpanded;

            List<GameObject> content = new();

            void Populate()
            {
                int start = container.childCount;
                buildContent?.Invoke();

                for (int i = start; i < container.childCount; i++)
                {
                    content.Add(container.GetChild(i).gameObject);
                }

                // The builder appends to the end of the tab; walk the new rows back up so they
                // sit under this section's header rather than below every later section.
                for (int i = 0; i < content.Count; i++)
                {
                    GameObject row = content[i];
                    MoveBesideHeader(sectionToggle, row.transform, i);
                    bool owned = row.TryGetComponent(out PanelSectionContentMarker marker) && marker.Owner != null;
                    if (!owned && !row.TryGetComponent(out PanelSectionBreaklineMarker _))
                    {
                        sectionToggle.RegisterContentContainer(row.transform);
                    }
                }
            }

            void Clear()
            {
                for (int i = 0; i < content.Count; i++)
                {
                    GameObject row = content[i];
                    if (row == null)
                    {
                        continue;
                    }

                    sectionToggle.UnregisterContentContainer(row.transform);

                    // Destroy is deferred to end of frame; deactivate first so the dying rows
                    // drop out of the layout pass that this collapse triggers.
                    row.SetActive(false);
                    UnityEngine.Object.Destroy(row);
                }

                content.Clear();
            }

            if (effectiveOpen)
            {
                Populate();
            }

            sectionToggle.SetExpandedWithoutNotify(effectiveOpen);
            sectionToggle.OnExpandedChanged += visible =>
            {
                Clear();
                if (visible)
                {
                    Populate();
                }

                if (stateKey != null)
                {
                    BasisMenuStateMemory.SetSection(stateKey, visible);
                }

                onExpandedChanged?.Invoke(visible);
            };

            return sectionToggle;
        }

        /// <summary>
        /// Flat-section finalizer for inline call sites: registers every child added to
        /// <paramref name="container"/> at or after <paramref name="startIndex"/> as the
        /// section's collapsible content (no nested group box). Capture the index right
        /// after creating the section toggle, add the rows directly to the container, then
        /// call this. Re-apply any conditional sub-visibility inside
        /// <paramref name="onExpandedChanged"/> (guard on the visible flag).
        /// </summary>
        public static void FinalizeFlatSectionFromIndex(
            PanelSectionToggle sectionToggle,
            RectTransform container,
            int startIndex,
            bool startExpanded,
            Action<bool> onExpandedChanged = null)
        {
            int count = container.childCount - startIndex;
            Component[] contents = new Component[count < 0 ? 0 : count];
            for (int i = 0; i < contents.Length; i++)
            {
                contents[i] = container.GetChild(startIndex + i);
            }

            FinalizeCollapsibleContents(sectionToggle, startExpanded, onExpandedChanged, contents);
        }

        /// <summary>
        /// Registers one or more existing controls or groups as content under a section toggle.
        /// Use this when content rows are already created and should collapse without adding another group.
        /// </summary>
        public static void FinalizeCollapsibleContents(
            PanelSectionToggle sectionToggle,
            bool defaultOpen,
            Action<bool> onExpandedChanged,
            params Component[] contents)
        {
            if (sectionToggle == null || contents == null)
            {
                return;
            }

            for (int i = 0; i < contents.Length; i++)
            {
                Component content = contents[i];
                if (content != null)
                {
                    sectionToggle.RegisterContentContainer(content);
                }
            }

            string stateKey = ResolveSectionKey(sectionToggle);
            bool effectiveOpen = stateKey != null ? BasisMenuStateMemory.GetSection(stateKey, defaultOpen) : defaultOpen;

            SetContentsActive(contents, effectiveOpen);
            sectionToggle.SetExpandedWithoutNotify(effectiveOpen);
            sectionToggle.OnExpandedChanged += visible =>
            {
                SetContentsActive(contents, visible);
                if (stateKey != null)
                {
                    BasisMenuStateMemory.SetSection(stateKey, visible);
                }
                onExpandedChanged?.Invoke(visible);
            };
        }

        /// <summary>
        /// Applies the same active state to every registered content item.
        /// </summary>
        private static void SetContentsActive(Component[] contents, bool active)
        {
            for (int i = 0; i < contents.Length; i++)
            {
                SetContentActive(contents[i], active);
            }
        }

        /// <summary>
        /// Uses the panel descriptor when available so panel components follow existing UI activation behavior.
        /// </summary>
        private static void SetContentActive(Component content, bool active)
        {
            if (content == null)
            {
                return;
            }
            switch (content)
            {
                case PanelComponent panelComponent:
                    panelComponent.Descriptor.SetActive(active);
                    return;
                case PanelElementDescriptor descriptor:
                    descriptor.SetActive(active);
                    return;
                default:
                    content.gameObject.SetActive(active);
                    return;
            }
        }

        private static string ResolveSectionKey(PanelSectionToggle sectionToggle)
        {
            if (!BasisMenuStateMemory.Enabled || !BasisMenuStateMemory.HasScope)
            {
                return null;
            }

            string title = sectionToggle != null && sectionToggle.Descriptor != null ? sectionToggle.Descriptor.Title : null;
            if (string.IsNullOrEmpty(title))
            {
                return null;
            }

            return BasisMenuStateMemory.NextSectionKey(title);
        }
    }
}
