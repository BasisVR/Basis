using Basis.BasisUI;
using Basis.Scripts.BasisSdk;
using Basis.Scripts.Drivers;
using NUnit.Framework;
using UnityEngine;

namespace Basis.Framework.Tests
{
    public class BasisSceneFactoryCameraTests
    {
        private GameObject host, worldWithCamera, worldWithoutCamera;
        private BasisLocalCameraDriver driver, savedInstance;
        private Transform savedSelfTransform;
        private BasisScene enteredWorld;
        private float savedEyeHeight;

        [SetUp]
        public void SetUp()
        {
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
            BasisLocalCameraDriver.Instance = driver;
            BasisHeightDriver.ScaledAvatarEyeHeight = 1f;
            worldWithCamera = new GameObject("world-with-camera");
            worldWithoutCamera = new GameObject("world-without-camera");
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
            Object.DestroyImmediate(worldWithCamera);
            Object.DestroyImmediate(worldWithoutCamera);
            Object.DestroyImmediate(host);
        }

        [Test]
        public void SceneWithoutCameraDoesNotKeepTheClipPlanesOfTheSceneBeforeIt()
        {
            driver.SetDesiredClipPlanes(1000f, 0.01f);
            Vector2 defaults = ClipPlanes();

            Vector2 before = EnterWorldWithCamera(0.05f, 5000f);
            Assert.That(before.x, Is.Not.EqualTo(defaults.x));
            Assert.That(before.y, Is.Not.EqualTo(defaults.y));

            BasisSceneFactory.ApplySceneCamera(worldWithoutCamera.AddComponent<BasisScene>());
            Assert.That(ClipPlanes(), Is.EqualTo(defaults));
        }

        [Test]
        public void SceneKeepsItsOwnClipPlanesOnceItsCameraIsGone()
        {
            Vector2 own = EnterWorldWithCamera(0.05f, 5000f);
            BasisScene scene = enteredWorld;
            Assert.That(scene.MainCamera == null, Is.True);

            BasisSceneFactory.ApplySceneCamera(worldWithoutCamera.AddComponent<BasisScene>());
            BasisSceneFactory.ApplySceneCamera(scene);
            Assert.That(ClipPlanes(), Is.EqualTo(own));
        }

        [Test]
        public void SceneWithoutCameraIsAcceptedBeforeThereIsALocalCamera()
        {
            BasisLocalCameraDriver.Instance = null;
            Assert.DoesNotThrow(() => BasisSceneFactory.ApplySceneCamera(worldWithoutCamera.AddComponent<BasisScene>()));
        }

        private Vector2 EnterWorldWithCamera(float near, float far)
        {
            BasisScene scene = enteredWorld = worldWithCamera.AddComponent<BasisScene>();
            GameObject camera = new GameObject("scene-camera");
            camera.transform.SetParent(worldWithCamera.transform);
            scene.MainCamera = camera.AddComponent<UnityEngine.Camera>();
            scene.MainCamera.nearClipPlane = near;
            scene.MainCamera.farClipPlane = far;
            BasisSceneFactory.ApplySceneCamera(scene);
            return ClipPlanes();
        }

        private Vector2 ClipPlanes() => new Vector2(driver.Camera.nearClipPlane, driver.Camera.farClipPlane);
    }
}
