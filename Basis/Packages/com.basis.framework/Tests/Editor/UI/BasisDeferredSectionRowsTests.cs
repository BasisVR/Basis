using System;
using System.Collections;
using Basis.BasisUI;
using Basis.Scripts.Drivers;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Basis.Tests.UI
{
    /// <summary>Sections whose rows are made on first need: made once, in place, kept, and let go of cleanly.</summary>
    [TestFixture]
    public class BasisDeferredSectionRowsTests
    {
        private const int LongRows = 20;

        private GameObject _root;
        private RectTransform _content;
        private PanelTabPage _page;

        [SetUp]
        public void SetUp()
        {
            BasisAddressablePrefabCache.ResetForTests(path => AssetDatabase.LoadAssetAtPath<GameObject>(path));
            _root = new GameObject("CanvasRoot", typeof(Canvas));
            _root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            _page = PanelTabPage.CreateVertical(_root.transform);
            Assert.That(_page, Is.Not.Null, "the tab page prefab did not load");
            _content = _page.Descriptor.ContentParent;
        }

        [TearDown]
        public void TearDown()
        {
            for (int Index = 0; Index <= LongRows; Index++)
            {
                BasisFrameClock.Tick(0f);
            }
            Object.DestroyImmediate(_root);
            BasisFrameClock.Tick(0f);
            BasisAddressablePrefabCache.ResetForTests(null);
        }

        [Test]
        public void RowsAreMadeOnFirstOpeningAndKept()
        {
            int builds = 0;
            PanelToggle row = null;
            PanelSectionToggle section = PanelSectionToggleHelpers.CreateDeferredBoxedSection(_content, "Rows", rows =>
            {
                builds++;
                row = PanelToggle.CreateNewEntry(rows);
            });

            Assert.That(builds, Is.Zero, "a closed section must not make its rows");
            section.SetExpanded(true);
            Assert.That(builds, Is.EqualTo(1));
            Assert.That(row.gameObject.activeInHierarchy, Is.True);
            Assert.That(PanelSectionToggle.GetOwningSection(row.transform), Is.SameAs(section));

            section.SetExpanded(false);
            Assert.That(row.gameObject.activeInHierarchy, Is.False);
            section.SetExpanded(true);
            Assert.That(builds, Is.EqualTo(1), "the rows are kept between openings");
        }

        [Test]
        public void RowsMadeWhileClosedStartUpAndTheSectionStaysClosed()
        {
            bool active = false;
            PanelToggle row = null;
            PanelSectionToggle section = PanelSectionToggleHelpers.CreateDeferredBoxedSection(_content, "Rows", rows =>
            {
                row = PanelToggle.CreateNewEntry(rows);
                active = row.gameObject.activeInHierarchy;
            });
            _page.gameObject.SetActive(false);

            Assert.That(section.BuildDeferredContent(), Is.True);
            Assert.That(active, Is.True, "a row made under a hidden parent never starts up");
            Assert.That(_page.gameObject.activeSelf, Is.False);
            _page.gameObject.SetActive(true);
            Assert.That(section.Expanded, Is.False);
            Assert.That(row.gameObject.activeInHierarchy, Is.False);
        }

        [Test]
        public void ALongSectionFillsUpOverTheNextFrames()
        {
            int made = 0;
            IEnumerator Rows(RectTransform rows)
            {
                for (; made < LongRows; made++)
                {
                    PanelToggle.CreateNewEntry(rows);
                    yield return null;
                }
            }
            PanelSectionToggle section = PanelSectionToggleHelpers.CreateDeferredLongSection(_content, "Long", Rows);

            section.SetExpanded(true);
            Assert.That(made, Is.GreaterThan(0).And.LessThan(LongRows));
            for (int Index = 0; Index < LongRows && made < LongRows; Index++)
            {
                BasisFrameClock.Tick(0f);
            }
            Assert.That(made, Is.EqualTo(LongRows));
        }

        [Test]
        public void ALongSectionIsWholeForACallerThatNeedsItNow()
        {
            int made = 0;
            IEnumerator Rows(RectTransform rows)
            {
                for (; made < LongRows; made++)
                {
                    PanelToggle.CreateNewEntry(rows);
                    yield return null;
                }
            }
            PanelSectionToggle section = PanelSectionToggleHelpers.CreateDeferredLongSection(_content, "Long", Rows);

            section.SetExpanded(true);
            section.BuildDeferredContent();
            Assert.That(made, Is.EqualTo(LongRows));
        }

        [Test]
        public void AReleasedRowLetsGoOfItsSetting()
        {
            BasisSettingsBinding<bool> binding = BasisSettingsDefaults.NPEnabled;
            int before = Handlers(binding);
            PanelToggle row = PanelToggle.CreateNewEntry(_content);
            row.AssignBinding(binding);
            Assert.That(Handlers(binding), Is.EqualTo(before + 1));
            row.OnReleaseEvent();
            Assert.That(Handlers(binding), Is.EqualTo(before));
        }

        private static int Handlers(BasisSettingsBinding<bool> binding)
        {
            Delegate changed = binding.OnChanged;
            return changed == null ? 0 : changed.GetInvocationList().Length;
        }
    }
}
