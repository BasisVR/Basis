using System;
using System.Collections.Generic;
using System.Reflection;
using Basis.BasisUI;
using Basis.Scripts.Drivers;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Basis.Tests.UI
{
    [TestFixture]
    public class BasisPerformanceSectionTests
    {
        private GameObject _root;
        private RectTransform _host;

        [SetUp]
        public void SetUp()
        {
            BasisAddressablePrefabCache.ResetForTests(path => AssetDatabase.LoadAssetAtPath<GameObject>(path));
            _root = new GameObject("CanvasRoot", typeof(Canvas));
            _root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            RectTransform canvasRect = (RectTransform)_root.transform;
            canvasRect.sizeDelta = new Vector2(1920, 1080);
            _host = (RectTransform)new GameObject("Host", typeof(RectTransform)).transform;
            _host.SetParent(canvasRect, false);
            _host.sizeDelta = new Vector2(1200, 1000);
        }

        [TearDown]
        public void TearDown()
        {
            SettingsProviderBottleneckHints.Release(null);
            BasisAddressablePrefabCache.ResetForTests(null);
            UnityEngine.Object.DestroyImmediate(_root);
        }

        [Test]
        public void TheRowToBlameIsMarked_AndNoOther()
        {
            Build(false);
            Show(BasisFrameBottleneckKind.Cpu, main: 20, render: 5, gpu: 6);
            AssertMarked(main: true, render: false, wait: false, gpu: false);

            Build(false);
            Show(BasisFrameBottleneckKind.Cpu, main: 10, render: 20, gpu: 6);
            AssertMarked(main: false, render: true, wait: false, gpu: false);

            Build(false);
            Show(BasisFrameBottleneckKind.Gpu, main: 5, render: 4, gpu: 20);
            AssertMarked(main: false, render: false, wait: false, gpu: true);

            Build(false);
            Show(BasisFrameBottleneckKind.FrameCap, main: 2, render: 1, gpu: 3);
            AssertMarked(main: false, render: false, wait: true, gpu: false);
        }

        [Test]
        public void RowsShowTheirMilliseconds_AndADashWithoutAGpuTimer()
        {
            Build(false);
            Show(BasisFrameBottleneckKind.Cpu, main: 5, render: 2.5, gpu: 0);
            Assert.That(SettingsProviderFrameBottleneck.MainRow.ValueText, Is.EqualTo("5.00 ms"));
            Assert.That(SettingsProviderFrameBottleneck.MainRow.Fill, Is.EqualTo(0.5f).Within(0.001f));
            Assert.That(SettingsProviderFrameBottleneck.RenderRow.ValueText, Is.EqualTo("2.50 ms"));
            Assert.That(SettingsProviderFrameBottleneck.GpuRow.ValueText, Is.EqualTo("-"));
        }

        [Test]
        public void TheLimitingSidesSettingsAreNamed_AndClickingOneOpensItsSection()
        {
            BuildPage();
            Show(BasisFrameBottleneckKind.Balanced, main: 9, render: 3, gpu: 9);
            Assert.That(SettingsProviderFrameBottleneck.Links.Count, Is.Zero);

            BuildPage();
            Show(BasisFrameBottleneckKind.Gpu, main: 5, render: 4, gpu: 20);
            BasisSettingLinkList links = SettingsProviderFrameBottleneck.Links;
            Assert.That(links.Count, Is.EqualTo(SettingsProviderBottleneckLinks.Listed));
            Assert.That(links[0].Text, Is.EqualTo(BasisLocalization.Get("settings.graphics.renderScale")));
            Assert.That(links[0].Help, Does.EndWith(links[0].Text).And.Not.EqualTo(links[0].Text));
            Assert.That(Row(BasisSettingsDefaults.RenderResolution), Is.Null, "its section is still closed and its rows unmade");

            links[0].Press();
            PanelComponent row = Row(BasisSettingsDefaults.RenderResolution);
            Assert.That(row, Is.Not.Null);
            Assert.That(PanelSectionToggle.GetOwningSection(row.transform).Expanded, Is.True);

            Assert.That(links.More, Is.Not.Null);
            links.More.Press();
            Assert.That(links.More, Is.Null);
            Assert.That(links.Count, Is.GreaterThan(SettingsProviderBottleneckLinks.Listed + 1));

            BuildPage();
            Show(BasisFrameBottleneckKind.Cpu, main: 20, render: 4, gpu: 5);
            Assert.That(SettingsProviderFrameBottleneck.Links[0].Text, Is.EqualTo(BasisLocalization.Get("settings.general.avatarRange")));
        }

        [Test]
        public void EveryLinkLeadsToALitRowOfTheGraphicsPage()
        {
            FieldInfo built = typeof(SettingsProviderBottleneckHints).GetField("_table", BindingFlags.NonPublic | BindingFlags.Static);
            BuildPage();
            SettingsProviderBottleneckHints.Bind(_page);
            Dictionary<string, BasisFrameCostSide> table = (Dictionary<string, BasisFrameCostSide>)built.GetValue(null);
            foreach (BasisFrameCostSide side in new[] { BasisFrameCostSide.Cpu, BasisFrameCostSide.Gpu })
            {
                foreach (SettingsProviderBottleneckLinks.Link link in SettingsProviderBottleneckLinks.For(side))
                {
                    foreach (SettingsProviderBottleneckLinks.Target target in link.Targets)
                    {
                        Assert.That(BasisLocalization.Get(target.TitleKey), Is.Not.EqualTo(target.TitleKey));
                        if (!target.Always)
                        {
                            continue; // A package brings and lights it.
                        }
                        Assert.That(table.TryGetValue(target.Key, out BasisFrameCostSide lit) && (lit & side) != 0, Is.True, target.Key);
                        if (link == SettingsProviderBottleneckLinks.Foveation)
                        {
                            continue; // Only there with a headset.
                        }
                        PanelComponent row = BasisPanelSearch.RevealControl(_page.ContentParent, control => control.BoundSettingKey == target.Key);
                        Assert.That(row, Is.Not.Null, target.Key);
                        List<PanelSectionToggle> chain = new List<PanelSectionToggle>();
                        PanelSectionToggle.GetSectionChain(PanelSectionToggle.GetOwningSection(row.transform), chain);
                        Assert.That(chain.ConvertAll(section => section.Descriptor.Title), Is.EqualTo(Array.ConvertAll(target.Sections, key => BasisLocalization.Get(key))), target.Key);
                    }
                }
            }
            Assert.That(SettingsProviderBottleneckLinks.GpuParts, Has.Length.EqualTo(BasisPerformanceBarData.GpuSegmentCount));
            Assert.That(SettingsProviderBottleneckLinks.CpuParts, Has.Length.EqualTo(BasisPerformanceBarData.CpuSegmentCount));
        }

        [Test]
        public void EveryVerdictHasItsOwnSentence()
        {
            HashSet<string> keys = new HashSet<string>();
            foreach (BasisFrameBottleneckKind kind in Enum.GetValues(typeof(BasisFrameBottleneckKind)))
            {
                Assert.That(keys.Add(SettingsProviderFrameBottleneck.HeldKeyFor(kind, false)), Is.True, kind.ToString());
            }
            Assert.That(keys.Add(SettingsProviderFrameBottleneck.HeldKeyFor(BasisFrameBottleneckKind.Cpu, true)), Is.True);
        }

        [Test]
        public void TheSwitchesComeOnlyWithTheDeveloperToggle()
        {
            Build(false);
            Assert.That(_host.GetComponentsInChildren<PanelToggle>(true), Is.Empty);
            Build(true);
            Assert.That(_host.GetComponentsInChildren<PanelToggle>(true), Has.Length.EqualTo(2));
        }

        [Test]
        public void AFullBarIsTheFrameBudget_ElseTheFrame()
        {
            Assert.That(BasisPerformanceRow.ScaleMs(11.1, 20), Is.EqualTo(11.1f).Within(0.001f));
            Assert.That(BasisPerformanceRow.ScaleMs(0, 20), Is.EqualTo(20f));
            Assert.That(BasisPerformanceRow.MsText(1.234f), Is.EqualTo("1.23 ms"));
            Assert.That(BasisPerformanceRow.MsText(float.NaN), Is.EqualTo("0.00 ms"));
        }

        private PanelElementDescriptor _page;

        private void BuildPage()
        {
            for (int i = _host.childCount - 1; i >= 0; i--)
            {
                UnityEngine.Object.DestroyImmediate(_host.GetChild(i).gameObject);
            }
            _page = PanelTabPage.CreateVertical(_host).Descriptor;
            Basis.BasisUI.SettingsProvider.BuildGraphicsPage(_page.ContentParent);
        }

        private PanelComponent Row(IBasisSettingsBinding binding) =>
            Array.Find(_page.GetComponentsInChildren<PanelComponent>(true), row => row.BoundSettingKey == binding.BindingKey);

        private void Build(bool developer)
        {
            for (int i = _host.childCount - 1; i >= 0; i--)
            {
                UnityEngine.Object.DestroyImmediate(_host.GetChild(i).gameObject);
            }
            SettingsProviderFrameBottleneck.BuildSection(_host, false, developer);
        }

        private static void Show(BasisFrameBottleneckKind kind, double main, double render, double gpu)
        {
            SettingsProviderFrameBottleneck.ShowReading(new BasisFrameBottleneckReading
            {
                Kind = kind, FrameMs = 20, TargetMs = 10, MainThreadMs = main, CpuBusyMs = main, RenderThreadMs = render, GpuMs = gpu, HasGpuTiming = gpu > 0
            });
        }

        private static void AssertMarked(bool main, bool render, bool wait, bool gpu)
        {
            Assert.That(SettingsProviderFrameBottleneck.MainRow.Marked, Is.EqualTo(main), "main thread");
            Assert.That(SettingsProviderFrameBottleneck.RenderRow.Marked, Is.EqualTo(render), "render thread");
            Assert.That(SettingsProviderFrameBottleneck.WaitRow.Marked, Is.EqualTo(wait), "waiting");
            Assert.That(SettingsProviderFrameBottleneck.GpuRow.Marked, Is.EqualTo(gpu), "GPU");
        }
    }
}
