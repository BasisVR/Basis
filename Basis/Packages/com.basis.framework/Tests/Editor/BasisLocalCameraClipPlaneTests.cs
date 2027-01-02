using Basis.BasisUI;
using Basis.Scripts.Drivers;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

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
        [TestCase(1.6f, 0.01f, 100f, 0.001f, 204.8f, TestName = "Inspector minimum becomes the closest near")]
        [TestCase(0.2f, 0.01f, 100f, 0.001f, 100f, TestName = "Inspector minimum becomes the closest near for a small avatar")]
        [TestCase(0.02f, 0.01f, 100f, 0.000625f, 100f, TestName = "Inspector minimum is still lowered further for a tiny avatar")]
        [TestCase(1.6f, 0.01f, 250f, 0.001f, 250f, TestName = "Inspector minimum becomes the closest near exactly at the safe limit")]
        [TestCase(1.6f, 0.01f, 300f, 0.0012f, 300f, TestName = "Inspector minimum follows the safe limit just past it")]
        [TestCase(1.6f, 0.01f, 1000f, 0.004f, 1000f, TestName = "Inspector minimum follows the safe limit for a large far plane")]
        [TestCase(0.5f, 0.01f, 1500f, 0.006f, 1500f, TestName = "Inspector minimum follows the safe limit for a small avatar")]
        [TestCase(1.6f, 0.01f, 5000f, 0.0125f, 5000f, TestName = "Inspector minimum is never raised past its eye height scaling")]
        [TestCase(1.95f, 0.01f, 100f, 0.001f, 249.6f, TestName = "Inspector minimum becomes the closest near just below the height where it turns unsafe")]
        [TestCase(2f, 0.01f, 100f, 0.001024f, 256f, TestName = "Inspector minimum follows the safe limit just above that height")]
        [TestCase(10f, 0.01f, 100f, 0.00512f, 1280f, TestName = "Inspector minimum follows the safe limit for a tall avatar")]
        [TestCase(100f, 0.01f, 100f, 0.0512f, 12800f, TestName = "Inspector minimum follows the safe limit past the scene's own value")]
        [TestCase(1.6f, 0.011f, 1000f, 0.011f, 1000f, TestName = "Just above the inspector minimum is kept as is")]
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

        [Test]
        public void InspectorMinimumDrawsWhatItsOwnValueWouldClip()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Assert.Ignore("This run has no graphics device.");
            }
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (!(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset) || unlit == null)
            {
                Assert.Ignore("The active render pipeline is not URP.");
            }

            const int layer = 31;
            Material material = new Material(unlit);
            material.SetColor("_BaseColor", Color.red);
            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.layer = layer;
            Assert.That(quad.TryGetComponent(out MeshRenderer quadRenderer), Is.True);
            quadRenderer.sharedMaterial = material;
            // 5 mm away: nearer than 0.01, further than 0.001.
            quad.transform.position = new Vector3(0f, 0f, 0.005f);
            RenderTexture target = new RenderTexture(32, 32, 32);
            Texture2D readback = new Texture2D(32, 32, TextureFormat.RGBA32, false);
            try
            {
                driver.Camera.cullingMask = 1 << layer;
                driver.Camera.clearFlags = CameraClearFlags.SolidColor;
                driver.Camera.backgroundColor = Color.black;
                driver.Camera.targetTexture = target;
                driver.Camera.GetUniversalAdditionalCameraData().renderPostProcessing = false;
                BasisHeightDriver.ScaledAvatarEyeHeight = 1.6f;

                driver.SetDesiredClipPlanes(100f, 0.01f);
                Assert.That(RenderCenter(target, readback).r, Is.GreaterThan(0.9f), "the surface 5 mm away is missing");

                driver.Camera.nearClipPlane = 0.01f;
                Assert.That(RenderCenter(target, readback).r, Is.LessThan(0.1f), "the surface should be clipped at 0.01, or this test proves nothing");
            }
            finally
            {
                driver.Camera.targetTexture = null;
                target.Release();
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(readback);
                Object.DestroyImmediate(quad);
                Object.DestroyImmediate(material);
            }
        }

        private Color RenderCenter(RenderTexture target, Texture2D readback)
        {
            // The first frame can still be waiting for the shader.
            driver.Camera.Render();
            driver.Camera.Render();
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            readback.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0, false);
            RenderTexture.active = previous;
            return readback.GetPixel(target.width / 2, target.height / 2);
        }
    }
}
