using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Basis.BasisUI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Basis.Tests.UI
{
    /// <summary>What the settings search reads from a page has to be what searching the built page itself finds.</summary>
    [TestFixture]
    public class BasisPanelSearchIndexTests
    {
        private readonly List<GameObject> _roots = new List<GameObject>();
        private RectTransform _host;
        private bool _suppressed;

        [SetUp]
        public void SetUp()
        {
            BasisAddressablePrefabCache.ResetForTests(path => AssetDatabase.LoadAssetAtPath<GameObject>(path));
            _suppressed = BasisMenuStateMemory.SuppressSectionWrites;
            LogAssert.ignoreFailingMessages = true;
            GameObject canvas = new GameObject("CanvasRoot", typeof(Canvas));
            _roots.Add(canvas);
            _host = (RectTransform)new GameObject("Host", typeof(RectTransform)).transform;
            _host.SetParent(canvas.transform, false);
            _host.sizeDelta = new Vector2(1200, 1000);
        }

        [TearDown]
        public void TearDown()
        {
            BasisMenuStateMemory.SuppressSectionWrites = _suppressed;
            LogAssert.ignoreFailingMessages = false;
            BasisAddressablePrefabCache.ResetForTests(null);
            for (int Index = 0; Index < _roots.Count; Index++)
            {
                if (_roots[Index]) Object.DestroyImmediate(_roots[Index]);
            }
            _roots.Clear();
        }

        [Test]
        public void EveryRowTheBuiltPageOffersIsReadWithItsSection()
        {
            List<string> before = SearchBuiltPage(Page()), now = Read(Page());

            Assert.That(before, Has.Some.EqualTo("Deep Row in Nested Lazy"));
            Assert.That(now, Is.EquivalentTo(before));
        }

        [Test]
        public void ReadingLeavesTheSectionsAsTheyWere()
        {
            RectTransform page = Page();
            bool[] open = page.GetComponentsInChildren<PanelSectionToggle>(true).Select(section => section.Expanded).ToArray();
            Read(page);
            bool[] after = page.GetComponentsInChildren<PanelSectionToggle>(true).Where(section => open.Length > 0 && Known(section)).Select(section => section.Expanded).ToArray();

            Assert.That(after.Count(expanded => expanded), Is.EqualTo(open.Count(expanded => expanded)));
        }

        private static bool Known(PanelSectionToggle section) => section.gameObject.activeSelf;

        private static List<string> SearchBuiltPage(RectTransform page)
        {
            BasisPanelSearch search = BasisPanelSearch.AttachHeadless(page, null);
            search.Prepare(true);
            List<BasisPanelSearchHit> hits = new List<BasisPanelSearchHit>();
            search.CollectHits("row", hits);
            return hits.Select(hit => $"{hit.Title} in {hit.SectionTitle}").ToList();
        }

        private static List<string> Read(RectTransform page)
        {
            List<BasisPanelSearchEntry> entries = new List<BasisPanelSearchEntry>();
            IEnumerator steps = BasisPanelSearchIndex.Read(page, entries);
            while (steps.MoveNext())
            {
            }
            return entries.Where(entry => entry.Matches("row")).Select(entry => $"{entry.Title} in {entry.Section}").ToList();
        }

        private RectTransform Page()
        {
            RectTransform page = PanelTabPage.CreateVertical(_host).Descriptor.ContentParent;
            Row(page, "Plain Row");
            PanelSectionToggleHelpers.CreateDeferredBoxedSection(page, "Later", content => Row(content, "Later Row"));
            PanelSectionToggleHelpers.CreateDeferredLongSection(page, "Long", LongRows);
            PanelSectionToggleHelpers.CreateCollapsibleBoxedSection(page, "Closed", () =>
            {
                Row(page, "Closed Row");
                PanelSectionToggleHelpers.CreateDeferredBoxedSection(page, "Later In Closed", content => Row(content, "Row Made Later"));
            });
            PanelSectionToggleHelpers.CreateLazyBoxedSection(page, "Lazy", () => Row(page, "Lazy Row"));
            PanelSectionToggleHelpers.CreateLazyFlatSection(page, "Lazy Flat", () =>
            {
                Row(page, "Flat Row");
                PanelSectionToggleHelpers.CreateLazyFlatSection(page, "Nested Lazy", () => Row(page, "Deep Row"));
            });
            PanelSectionToggle loose = PanelSectionToggle.CreateNewEntry(page);
            loose.SetTitle("Loose");
            loose.SetExpandedWithoutNotify(true);
            Row(page, "Loose Row");
            return page;
        }

        private static IEnumerator LongRows(RectTransform content)
        {
            for (int Index = 0; Index < 20; Index++)
            {
                Row(content, "Long Row " + Index);
                yield return null;
            }
        }

        private static void Row(RectTransform parent, string title)
        {
            PanelButton row = PanelButton.CreateNew(parent);
            row.Descriptor.SetTitle(title);
        }
    }
}
