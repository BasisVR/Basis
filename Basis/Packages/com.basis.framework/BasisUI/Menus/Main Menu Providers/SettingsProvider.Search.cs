using Unity.Scripting.LifecycleManagement;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace Basis.BasisUI
{
    /// <summary>
    /// Search across the whole Settings menu, driven from the panel header's Search button rather
    /// than a field on every page. The popup owns the typing and the result list; this side owns the
    /// index: the words of every control on every tab, the ones nobody opened and the rows of closed
    /// sections included, so a setting can be found from wherever the user happens to be.
    ///
    /// <para>The words can only be read from built rows, so the tabs are built out of sight while the
    /// popup is open, a few milliseconds of it per frame. Typing only looks through the words. They are
    /// kept when the menu closes and answer at once the next time, until each tab has been read again.</para>
    /// </summary>
    [NoAutoStaticsCleanup]
    public partial class SettingsProvider
    {
        /// <summary>How long the popup gets to open before the reading starts, and what of it a frame may hold.</summary>
        private const float ReadDelay = 0.3f, ReadSecondsPerFrame = 0.003f;

        private sealed class TabSearch
        {
            public string Key;
            public int Index;
            public PanelTabPage Page;
            public BasisPanelSearch Search;
        }

        private sealed class TabWords
        {
            public List<BasisPanelSearchEntry> Entries;
            /// <summary>Read since the menu opened, and the user has not been on the tab since.</summary>
            public bool Current;
        }

        private static readonly List<TabSearch> _tabSearches = new();
        private static readonly Dictionary<string, TabWords> _searchIndex = new();
        private static string _searchIndexLanguage;
        private static bool _searchIndexDeveloper;

        private static PanelTabGroup _searchTabGroup;
        private static string _searchQuery = string.Empty;
        private static Coroutine _searchIndexRoutine;

        /// <summary>
        /// Drops all search state and binds to a freshly built tab group. Called when the panel is
        /// (re)opened and when it is released, so nothing points at a torn-down page.
        /// </summary>
        private static void ResetSearch(PanelTabGroup tabGroup)
        {
            StopSearchRoutines();
            _tabSearches.Clear();
            _lazyTabs.Clear();
            foreach (TabWords words in _searchIndex.Values)
            {
                words.Current = false;
            }
            _searchQuery = string.Empty;
            _searchTabGroup = tabGroup;
        }

        private static void StopSearchRoutines()
        {
            if (_searchTabGroup != null && _searchIndexRoutine != null)
            {
                _searchTabGroup.StopCoroutine(_searchIndexRoutine);
            }

            _searchIndexRoutine = null;
        }

        /// <summary>
        /// Makes a freshly built tab searchable. Headless: the page keeps its whole layout for
        /// content, and the header popup is what the user types into.
        /// </summary>
        private static void AttachTabSearch(string tabKey, int index, PanelTabPage page)
        {
            if (page == null || _searchTabGroup == null) return;

            BasisPanelSearch search = BasisPanelSearch.AttachHeadless(page.Descriptor.ContentParent, page);
            if (search == null) return;

            _tabSearches.Add(new TabSearch
            {
                Key = tabKey,
                Index = index,
                Page = page,
                Search = search,
            });
        }

        // ------------------
        // ANSWERING THE POPUP
        // ------------------

        /// <summary>
        /// Everything matching, in the order of the tabs, from what has been read so far. An empty query only starts the reading:
        /// the popup asks with one when it opens. The popup is told to ask again when there is more for its query.
        /// </summary>
        private static void CollectSearchResults(string query, List<BasisPanelSearchResult> results)
        {
            _searchQuery = BasisPanelSearch.Normalize(query).ToLowerInvariant();
            if (_searchQuery.Length == 0)
            {
                // Rows may have come and gone on the tabs the user has been on.
                StopSearchRoutines();
                for (int i = 0; i < _lazyTabs.Count; i++)
                {
                    if (_lazyTabs[i].Shown && _searchIndex.TryGetValue(_lazyTabs[i].Key, out TabWords read))
                    {
                        read.Current = false;
                    }
                }
                StartReadingTabs();
                return;
            }
            StartReadingTabs();

            for (int i = 0; i < _lazyTabs.Count; i++)
            {
                LazyTab tab = _lazyTabs[i];
                if (!IsTabButtonActive(tab.Index) || !_searchIndex.TryGetValue(tab.Key, out TabWords words))
                {
                    continue;
                }

                string tabKey = tab.Key, tabName = TabLabel(tabKey);
                for (int h = 0; h < words.Entries.Count; h++)
                {
                    BasisPanelSearchEntry entry = words.Entries[h];
                    if (!entry.Matches(_searchQuery))
                    {
                        continue;
                    }
                    string section = entry.Section;
                    results.Add(new BasisPanelSearchResult(
                        entry.Title,
                        string.IsNullOrEmpty(section) || section == entry.Title ? tabName : $"{tabName} › {section}",
                        () => OpenSearchResult(tabKey, entry)));
                }
            }

            CollectModeratorResults(results);
            BasisReadoutWindow.CollectSearchResults(_searchQuery, results);
            if (_searchIndexRoutine != null)
            {
                BasisPanelSearchPopup.ExpectMoreResults();
            }
        }

        private static readonly (string Title, string Tooltip)[] s_moderatorTools =
        {
            (ModeratorTabKey, "settings.moderator.byUuid.tooltip"),
            ("settings.moderator.byUuid", "settings.moderator.byUuid.tooltip"),
            ("settings.moderator.everyone", "settings.moderator.everyone.tooltip"),
            ("settings.moderator.autoRefresh", "settings.admin.autoRefresh.tooltip"),
        };

        /// <summary>The moderator tools are in the Players window; who looks for them here is sent there.</summary>
        private static void CollectModeratorResults(List<BasisPanelSearchResult> results)
        {
            if (!BasisNetworkModeration.LocalPlayerIsModerator())
            {
                return;
            }
            for (int i = 0; i < s_moderatorTools.Length; i++)
            {
                string title = BasisLocalization.Get(s_moderatorTools[i].Title);
                string words = BasisPanelSearch.Normalize(title + " " + BasisLocalization.Get(s_moderatorTools[i].Tooltip)).ToLowerInvariant();
                if (words.Contains(_searchQuery))
                {
                    results.Add(new BasisPanelSearchResult(title, UserListProvider.StaticTitle, () => OpenToTab(ModeratorTabKey)));
                }
            }
        }

        private static TabSearch FindTabSearch(string tabKey)
        {
            for (int i = 0; i < _tabSearches.Count; i++)
            {
                if (_tabSearches[i].Key == tabKey) return _tabSearches[i];
            }
            return null;
        }

        /// <summary>
        /// Whether a tab is currently offered on the strip. Permission-gated tabs are registered but
        /// hidden when the local player lacks the permission — search must not build or surface them,
        /// both because their settings are not available and because building the admin page starts
        /// its server fetches.
        /// </summary>
        private static bool IsTabButtonActive(int index)
        {
            if (_searchTabGroup == null || index < 0 || index >= _searchTabGroup.SelectionButtons.Count)
            {
                return false;
            }

            PanelButton button = _searchTabGroup.SelectionButtons[index];
            return button != null && button.gameObject.activeSelf;
        }

        // ------------------
        // READING THE TABS
        // ------------------

        private static bool NeedsReading(LazyTab tab) =>
            IsTabButtonActive(tab.Index) && !(_searchIndex.TryGetValue(tab.Key, out TabWords words) && words.Current);

        private static void StartReadingTabs()
        {
            if (_searchTabGroup == null || !_searchTabGroup.isActiveAndEnabled)
            {
                return;
            }
            string language = BasisLocalization.CurrentLanguage;
            bool developer = BasisSettingsDefaults.ShowDeveloperTab.RawValue;
            if (_searchIndexLanguage != language || _searchIndexDeveloper != developer)
            {
                _searchIndexLanguage = language;
                _searchIndexDeveloper = developer;
                _searchIndex.Clear();
            }
            if (_searchIndexRoutine != null || !_lazyTabs.Exists(NeedsReading))
            {
                return;
            }
            _searchIndexRoutine = _searchTabGroup.StartCoroutine(ReadTabs());
        }

        /// <summary>
        /// Reads every tab that is not known yet, building the ones nobody opened. Between two steps the frame ends once its
        /// share is used up. Closing the popup ends it, and what was not read by then is read the next time.
        /// </summary>
        private static IEnumerator ReadTabs()
        {
            PanelTabGroup group = _searchTabGroup;
            yield return new WaitForSecondsRealtime(ReadDelay);
            double start = Time.realtimeSinceStartupAsDouble;
            for (int i = 0; i < _lazyTabs.Count && BasisPanelSearchPopup.HasInstance; i++)
            {
                LazyTab tab = _lazyTabs[i];
                if (!NeedsReading(tab))
                {
                    continue;
                }

                bool built = tab.Built;
                PanelTabPage page = RealizeTab(group, tab, forSearch: true);
                List<BasisPanelSearchEntry> entries = new();
                if (page != null && !page.IsReleased)
                {
                    if (!built)
                    {
                        // What a page only does in its first frame may add rows.
                        yield return null;
                        start = Time.realtimeSinceStartupAsDouble;
                    }
                    IEnumerator steps = BasisPanelSearchIndex.Read(page.Descriptor.ContentParent, entries);
                    while (BasisPanelSearchPopup.HasInstance && !page.IsReleased && steps.MoveNext())
                    {
                        if (Time.realtimeSinceStartupAsDouble - start >= ReadSecondsPerFrame)
                        {
                            yield return null;
                            start = Time.realtimeSinceStartupAsDouble;
                        }
                    }
                    if (!tab.Shown && !page.IsReleased)
                    {
                        page.HideImmediate();
                    }
                }
                if (!BasisPanelSearchPopup.HasInstance)
                {
                    break;
                }

                bool news = !_searchIndex.TryGetValue(tab.Key, out TabWords old) || AnswerDiffers(old.Entries, entries);
                _searchIndex[tab.Key] = new TabWords { Entries = entries, Current = true };
                if (news && _searchQuery.Length > 0)
                {
                    BasisPanelSearchPopup.MarkDirty();
                }
            }

            _searchIndexRoutine = null;
            if (_searchQuery.Length > 0)
            {
                BasisPanelSearchPopup.MarkDirty();
            }
        }

        /// <summary>Whether the open query gets other rows from <paramref name="now"/> than it got from <paramref name="before"/>.</summary>
        private static bool AnswerDiffers(List<BasisPanelSearchEntry> before, List<BasisPanelSearchEntry> now)
        {
            int a = 0, b = 0;
            while (true)
            {
                while (a < before.Count && !before[a].Matches(_searchQuery)) a++;
                while (b < now.Count && !now[b].Matches(_searchQuery)) b++;
                if (a == before.Count || b == now.Count)
                {
                    return a != before.Count || b != now.Count;
                }
                if (before[a].Title != now[b].Title || before[a].Section != now[b].Section)
                {
                    return true;
                }
                a++;
                b++;
            }
        }

        // ------------------
        // GOING TO A RESULT
        // ------------------

        /// <summary>
        /// Jumps to the tab a result lives on, building it if need be. The popup has already closed itself by the time this
        /// runs, so the page the user lands on is the one they were looking for with nothing over it.
        /// </summary>
        private static void OpenSearchResult(string tabKey, BasisPanelSearchEntry entry)
        {
            NavigateToTab(_searchTabGroup, tabKey);
            FindTabSearch(tabKey)?.Search?.ScrollTo(entry.Title, entry.Sections);
        }

        public static async Task<PanelComponent> RevealSetting(string bindingKey)
        {
            if (string.IsNullOrEmpty(bindingKey)) return null;
            try
            {
                BasisMainMenu.Open();
                await Awaitable.NextFrameAsync();
                BasisMenuActionProvider<BasisMainMenu> provider = BasisMainMenu.FindProvider(StaticTitle);
                if (!BasisMainMenu.Instance || provider == null) return null;
                BasisMenuPromptRestore.Clear();
                if (BasisMainMenu.ActiveMenuTitle != StaticTitle) provider.RunAction();
                await Awaitable.NextFrameAsync();
                PanelTabGroup group = _searchTabGroup;
                if (group == null || BasisMainMenu.ActiveMenuTitle != StaticTitle) return null;
                if (BasisReadoutWindow.Has(bindingKey)) return await BasisMenuLocation.ShowControl(BasisReadoutWindow.OpenAt(bindingKey));
                Predicate<PanelComponent> match = control => control != null && control.BoundSettingKey == bindingKey;
                // The tab a search has read it on comes first, which saves building all those before it.
                foreach (KeyValuePair<string, TabWords> known in _searchIndex)
                {
                    LazyTab tab = _lazyTabs.Find(lazy => lazy.Key == known.Key);
                    if (tab == null || !IsTabButtonActive(tab.Index) || !known.Value.Entries.Exists(entry => entry.Binding == bindingKey)) continue;
                    PanelTabPage page = tab.Built ? null : RealizeTab(group, tab, forSearch: true);
                    if (page != null && !page.IsReleased) page.HideImmediate();
                    if (TryRevealOnTab(group, tab.Key, match, out PanelComponent found)) return await BasisMenuLocation.ShowControl(found);
                    break;
                }
                for (int i = 0; i < _tabSearches.Count; i++)
                {
                    if (_searchTabGroup != group) return null;
                    if (TryRevealOnTab(group, _tabSearches[i].Key, match, out PanelComponent found)) return await BasisMenuLocation.ShowControl(found);
                }
                for (int i = 0; i < _lazyTabs.Count; i++)
                {
                    if (_searchTabGroup != group) return null;
                    LazyTab lazy = _lazyTabs[i];
                    if (lazy.Built || !IsTabButtonActive(lazy.Index)) continue;
                    PanelTabPage page = RealizeTab(group, lazy, forSearch: true);
                    if (page != null && !page.IsReleased) page.HideImmediate();
                    await Awaitable.NextFrameAsync();
                    if (_searchTabGroup != group) return null;
                    if (TryRevealOnTab(group, lazy.Key, match, out PanelComponent found)) return await BasisMenuLocation.ShowControl(found);
                }
                return null;
            }
            catch (OperationCanceledException)
            {
                return null;
            }
        }

        private static bool TryRevealOnTab(PanelTabGroup group, string tabKey, Predicate<PanelComponent> match, out PanelComponent found)
        {
            found = null;
            TabSearch tab = FindTabSearch(tabKey);
            if (tab == null || tab.Page == null || !IsTabButtonActive(tab.Index)) return false;
            RectTransform content = tab.Page.Descriptor.ContentParent;
            if (BasisPanelSearch.RevealControl(content, match) == null) return false;
            NavigateToTab(group, tabKey);
            found = BasisPanelSearch.RevealControl(content, match);
            return true;
        }
    }
}
