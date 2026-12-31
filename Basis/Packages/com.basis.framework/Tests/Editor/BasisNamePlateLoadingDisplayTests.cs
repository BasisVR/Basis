using Basis.Scripts.Device_Management;
using Basis.Scripts.UI.NamePlate;
using NUnit.Framework;
using UnityEngine;

namespace Basis.Tests.IK
{
    /// <summary>
    /// What a nameplate makes of avatar-load reports, driven through the real
    /// <see cref="BasisRemoteNamePlate.ProgressReport"/> path, including the BasisDeviceManagement main-thread
    /// queue the reports marshal through (drained by hand here, since no event driver runs in edit mode).
    /// </summary>
    public class BasisNamePlateLoadingDisplayTests
    {
        private GameObject _root;
        private BasisRemoteNamePlate _plate;

        [SetUp]
        public void SetUp()
        {
            DrainMainThreadQueue();
            _root = new GameObject("PlateUnderTest");
            _plate = _root.AddComponent<BasisRemoteNamePlate>();
        }

        [TearDown]
        public void TearDown()
        {
            DrainMainThreadQueue();
            if (_root != null) Object.DestroyImmediate(_root);
        }

        private static void DrainMainThreadQueue()
        {
            while (BasisDeviceManagement.mainThreadActions.TryDequeue(out System.Action action))
            {
                action?.Invoke();
            }
        }

        private void Report(float progress, string info)
        {
            _plate.ProgressReport("test", progress, info);
            DrainMainThreadQueue();
        }

        private void AssertLoading(float progress, string info)
        {
            Assert.IsTrue(_plate.HasProgressBarVisible);
            Assert.AreEqual(progress, _plate.State.Progress, 1e-4f);
            Assert.AreEqual(info, _plate.LoadingInfo);
        }

        private void AssertIdle()
        {
            Assert.IsFalse(_plate.HasProgressBarVisible);
            Assert.Less(_plate.State.Progress, 0f);
            Assert.IsNull(_plate.LoadingInfo);
        }

        [Test]
        public void EveryReport_MovesTheBar()
        {
            Report(41f, "Downloading 41%");
            AssertLoading(0.41f, "Downloading 41%");
            Report(44f, "Downloading 44%");
            AssertLoading(0.44f, "Downloading 44%");
        }

        [Test]
        public void CompletionReport_HidesTheBar_UntilTheNextLoad()
        {
            AssertIdle();
            Report(100f, "Avatar ready");
            AssertIdle();
            Report(60f, "Downloading 60%");
            Report(100f, "Avatar ready");
            AssertIdle();
            Report(10f, "Downloading 10%");
            AssertLoading(0.1f, "Downloading 10%");
        }

        [Test]
        public void HiddenPlate_KeepsTrackOfTheLoad_AndItsColliderIsOff()
        {
            BoxCollider collider = _root.AddComponent<BoxCollider>();
            bool namesWereEnabled = BasisRemoteNamePlateDriver.NamePlateEnabled;
            try
            {
                Report(30f, "Downloading 30%");
                BasisRemoteNamePlateDriver.NamePlateEnabled = false;
                _plate.RefreshActiveState();
                Assert.IsFalse(_root.activeSelf);
                Assert.IsFalse(collider.enabled);

                Report(60f, "Downloading 60%");
                AssertLoading(0.6f, "Downloading 60%");
                Report(100f, "Avatar ready");

                BasisRemoteNamePlateDriver.NamePlateEnabled = true;
                _plate.RefreshActiveState();
                Assert.IsTrue(_root.activeSelf);
                Assert.IsTrue(collider.enabled);
                AssertIdle();
            }
            finally
            {
                BasisRemoteNamePlateDriver.NamePlateEnabled = namesWereEnabled;
            }
        }
    }
}
