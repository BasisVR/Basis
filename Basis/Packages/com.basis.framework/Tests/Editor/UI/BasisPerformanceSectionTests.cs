using System;
using System.Collections.Generic;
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
