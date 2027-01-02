using Basis.BasisUI;
using Basis.Scripts.Drivers;
using NUnit.Framework;
using UnityEngine;

namespace Basis.Framework.Tests
{
    public class BasisLocalCameraClipPlaneTests
    {
        private GameObject host;
        private BasisLocalCameraDriver driver, savedInstance;
        private Transform savedSelfTransform;
        private float savedEyeHeight;

        [SetUp]
        public void SetUp()
        {
            if (Application.isMobilePlatform)
            {
                Assert.Ignore("The PC clip plane rule does not apply to mobile hardware.");
            }
            if (BasisSettingsDefaults.UseCameraClipOverride.RawValue)
            {
                Assert.Ignore("The clip plane override is on in this editor's settings.");
            }
            savedInstance = BasisLocalCameraDriver.Instance;
            savedSelfTransform = BasisLocalCameraDriver.SelfTransform;
            savedEyeHeight = BasisHeightDriver.ScaledAvatarEyeHeight;
            host = new GameObject("local-camera");
            driver = host.AddComponent<BasisLocalCameraDriver>();
            driver.Camera = host.AddComponent<UnityEngine.Camera>();
            BasisLocalCameraDriver.SelfTransform = host.transform;
        }

        [TearDown]
        public void TearDown()
        {
            if (host == null)
            {
                return;
            }
            BasisHeightDriver.ScaledAvatarEyeHeight = savedEyeHeight;
            BasisLocalCameraDriver.Instance = savedInstance;
            BasisLocalCameraDriver.SelfTransform = savedSelfTransform;
            Object.DestroyImmediate(host);
        }

        // eye height, scene near, scene far, expected near, expected far
        [TestCase(1.6f, 0.005f, 1000f, 0.005f, 1000f, TestName = "Scene near is kept when scaling would raise it")]
        [TestCase(1.6f, 0.005f, 100f, 0.005f, 204.8f, TestName = "Scene near is kept when the far plane is raised")]
        [TestCase(10f, 0.006f, 1000f, 0.006f, 1280f, TestName = "Scene near is kept for a tall avatar")]
        [TestCase(1.6f, 0.004f, 1000f, 0.004f, 1000f, TestName = "Scene near is kept exactly at the safe limit")]
        [TestCase(1.6f, 0.002f, 2000f, 0.008f, 2000f, TestName = "Scene near is raised only to the safe limit when the scene's own ratio is unsafe")]
        [TestCase(10f, 0.005f, 1000f, 0.00512f, 1280f, TestName = "Scene near is raised only to the safe limit when a tall avatar raises the far plane")]
        [TestCase(1.6f, 0.005f, 5000f, 0.0125f, 5000f, TestName = "Scene near is never raised past its eye height scaling")]
        [TestCase(0.1f, 0.00005f, 10f, 0.0001f, 12.8f, TestName = "Scene near is raised to the smallest safe near")]
        [TestCase(1.6f, 0.3f, 1000f, 0.05f, 1000f, TestName = "Scene near is still lowered when it is too far out")]
        [TestCase(1.6f, 0.02f, 1000f, 0.02f, 1000f, TestName = "Scene near already in range is unchanged")]
        [TestCase(0.2f, 0.02f, 1000f, 0.00625f, 1000f, TestName = "Scene near is still lowered for a small avatar")]
        public void PcClipPlanes(float eyeHeight, float sceneNear, float sceneFar, float expectedNear, float expectedFar)
        {
            BasisHeightDriver.ScaledAvatarEyeHeight = eyeHeight;
            driver.SetDesiredClipPlanes(sceneFar, sceneNear);
            Assert.That(driver.Camera.nearClipPlane, Is.EqualTo(expectedNear).Within(1e-6f));
            Assert.That(driver.Camera.farClipPlane, Is.EqualTo(expectedFar).Within(0.01f));
        }

        [TestCase(0.005f, 100f)]
        [TestCase(0.005f, 1500f)]
        [TestCase(0.01f, 100f)]
        [TestCase(0.01f, 1500f)]
        [TestCase(0.01f, 20000f)]
        [TestCase(0.05f, 100f)]
        [TestCase(0.3f, 1000f)]
        public void PcNearPlaneNeverJumpsAsTheAvatarGrows(float sceneNear, float sceneFar)
        {
            const float step = 1.01f;
            float previous = 0f;
            for (float eyeHeight = 0.01f; eyeHeight < 2000f; eyeHeight *= step)
            {
                BasisHeightDriver.ScaledAvatarEyeHeight = eyeHeight;
                driver.SetDesiredClipPlanes(sceneFar, sceneNear);
                float near = driver.Camera.nearClipPlane;
                float scaledNear = Mathf.Clamp(sceneNear, eyeHeight / 128f, eyeHeight / 32f);
                Assert.That(near, Is.LessThanOrEqualTo(scaledNear * 1.0001f), $"further out than the eye height scaling at {eyeHeight} m");
                if (near < scaledNear * 0.9999f)
                {
                    Assert.That(driver.Camera.farClipPlane / near, Is.LessThanOrEqualTo(BasisLocalCameraDriver.MaxSafeClipRatio * 1.0001f), $"unsafe ratio at {eyeHeight} m");
                }
                if (previous > 0f)
                {
                    // Eye height grows by 1 % a step, so the near plane may not grow by more than that, and never shrinks.
                    Assert.That(near / previous, Is.InRange(0.9999f, step * 1.0001f), $"jump at {eyeHeight} m");
                }
                previous = near;
            }
        }
    }
}
