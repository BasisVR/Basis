using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Basis.BasisUI
{
    /// <summary>What a search knows about one control: words only, so it outlives the rows it was read from.</summary>
    internal sealed class BasisPanelSearchEntry
    {
        private static readonly string[] NoSections = Array.Empty<string>();

        public readonly string Title, Binding;
        private readonly string _words;
        /// <summary>The sections over the control, outermost first. A section header has itself as the last one.</summary>
        public readonly string[] Sections;

        public BasisPanelSearchEntry(string title, string words, string[] sections, string binding)
        {
            Title = title;
            _words = words;
            Sections = sections ?? NoSections;
            Binding = binding;
        }

        public string Section => Sections.Length > 0 ? Sections[Sections.Length - 1] : null;

        /// <summary><paramref name="query"/> is in lower case.</summary>
        public bool Matches(string query) => _words.IndexOf(query, StringComparison.Ordinal) >= 0;
    }

    /// <summary>
    /// Reads every control of a page into entries: the ones under closed and nested sections too, and those of sections
    /// that only have rows while they are open.
    /// </summary>
    internal static class BasisPanelSearchIndex
    {
        private const int MaxDepth = 8;

        /// <summary>
        /// One step makes the rows of one section or opens, reads and closes one. The caller decides how many fit into a frame.
        /// The page has to be switched on, or the rows made here would never start up.
        /// </summary>
        public static IEnumerator Read(RectTransform page, List<BasisPanelSearchEntry> entries)
        {
            while (page != null && PanelSectionToggleHelpers.BuildNextRows(page))
            {
                yield return null;
            }
            if (page == null)
            {
                yield break;
            }

            List<PanelComponent> controls = new();
            Dictionary<Transform, PanelSectionToggle> loose = new();
            page.GetComponentsInChildren(true, controls);
            FindLooseRows(controls, loose);
            for (int Index = 0; Index < controls.Count; Index++)
            {
                PanelComponent control = controls[Index];
                if (control == null)
                {
                    continue;
                }
                Add(control, loose, entries);
                if (control is PanelSectionToggle section && HasRowsOnlyWhileOpen(section))
                {
                    ReadClosedSection(section, entries, 0);
                    yield return null;
                }
            }
        }

        private static bool HasRowsOnlyWhileOpen(PanelSectionToggle section)
        {
            if (section.Expanded || section.HasDeferredContent)
            {
                return false;
            }
            List<Transform> contents = new();
            section.GetContentContainers(contents);
            return contents.Count == 0;
        }

        /// <summary>Opened, read and closed in one go, so nothing of it is ever seen.</summary>
        private static void ReadClosedSection(PanelSectionToggle section, List<BasisPanelSearchEntry> entries, int depth)
        {
            bool suppressed = BasisMenuStateMemory.SuppressSectionWrites;
            BasisMenuStateMemory.SuppressSectionWrites = true;
            try
            {
                section.SetExpanded(true);
                List<Transform> contents = new();
                List<PanelComponent> controls = new();
                Dictionary<Transform, PanelSectionToggle> loose = new();
                section.GetContentContainers(contents);
                for (int Index = 0; Index < contents.Count; Index++)
                {
                    PanelSectionToggleHelpers.BuildAllRows(contents[Index]);
                    contents[Index].GetComponentsInChildren(true, controls);
                    FindLooseRows(controls, loose);
                    for (int Control = 0; Control < controls.Count; Control++)
                    {
                        Add(controls[Control], loose, entries);
                        if (depth < MaxDepth && controls[Control] is PanelSectionToggle nested && HasRowsOnlyWhileOpen(nested))
                        {
                            ReadClosedSection(nested, entries, depth + 1);
                        }
                    }
                }
            }
            finally
            {
                section.SetExpanded(false);
                BasisMenuStateMemory.SuppressSectionWrites = suppressed;
            }
        }

        /// <summary>An open section that registered no rows owns what lies between its header and the next one.</summary>
        private static void FindLooseRows(List<PanelComponent> controls, Dictionary<Transform, PanelSectionToggle> loose)
        {
            List<Transform> contents = new();
            for (int Index = 0; Index < controls.Count; Index++)
            {
                if (!(controls[Index] is PanelSectionToggle section) || !section.Expanded || section.transform.parent == null)
                {
                    continue;
                }
                section.GetContentContainers(contents);
                if (contents.Count > 0)
                {
                    continue;
                }
                Transform parent = section.transform.parent;
                for (int Row = section.transform.GetSiblingIndex() + 1; Row < parent.childCount; Row++)
                {
                    Transform row = parent.GetChild(Row);
                    if (row.GetComponent<PanelSectionToggle>() != null)
                    {
                        break;
                    }
                    loose[row] = section;
                }
            }
        }

        private static PanelSectionToggle Owner(Transform node, Dictionary<Transform, PanelSectionToggle> loose)
        {
            for (Transform current = node; current != null; current = current.parent)
            {
                if (current.TryGetComponent(out PanelSectionContentMarker marker) && marker.Owner != null)
                {
                    return marker.Owner;
                }
                if (loose.TryGetValue(current, out PanelSectionToggle section))
                {
                    return section;
                }
            }
            return null;
        }

        private static void Add(PanelComponent control, Dictionary<Transform, PanelSectionToggle> loose, List<BasisPanelSearchEntry> entries)
        {
            if (control is PanelTabPage || !control.TryGetComponent(out PanelComponent first) || first != control)
            {
                return;
            }
            PanelElementDescriptor descriptor = control.Descriptor;
            string words = BasisPanelSearch.BuildHaystack(descriptor);
            string title = descriptor != null ? descriptor.Title : null;
            if (string.IsNullOrEmpty(title))
            {
                title = descriptor != null ? descriptor.Description : null;
            }
            if (words == null || string.IsNullOrEmpty(title))
            {
                return;
            }

            List<string> sections = null;
            PanelSectionToggle over = control as PanelSectionToggle;
            if (over == null)
            {
                over = Owner(control.transform, loose);
            }
            for (int Depth = 0; over != null && Depth <= MaxDepth; Depth++)
            {
                (sections ??= new List<string>()).Insert(0, over.Descriptor != null ? over.Descriptor.Title : null);
                over = Owner(over.transform, loose);
            }
            entries.Add(new BasisPanelSearchEntry(title, words, sections?.ToArray(), control.BoundSettingKey));
        }
    }
}
