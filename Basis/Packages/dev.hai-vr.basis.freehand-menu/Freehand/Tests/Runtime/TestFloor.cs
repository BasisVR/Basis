using System.Collections;
using Basis.Scripts.BasisSdk.Players;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace HVR.Freehand.Tests
{
    // A floor for Basis' own local player, once for every test of this assembly. The test scene is empty: without it the player falls forever, and every 5 s Basis
    // tries to respawn it, finds no BasisScene and logs "Missing BasisScene!" (an error that fails whichever test it lands in, and stops that test before its
    // clean-up). Only a collider: nothing is drawn, so the pictures of the menu do not change.
    [SetUpFixture]
    public class TestFloor
    {
        public static float Top { get; private set; }
        private static GameObject s_floor;

        [OneTimeSetUp]
        public void Make()
        {
            if (s_floor != null) return;
            BasisLocalPlayer p = BasisLocalPlayer.Instance;
            Top = p != null && p.PlayerSelf != null ? Mathf.Min(0f, p.PlayerSelf.position.y) - 0.05f : 0f;   // under the player, even when it has already started to fall
            s_floor = new GameObject("Freehand test floor");
            s_floor.transform.position = new Vector3(0f, Top - 0.5f, 0f);
            BoxCollider box = s_floor.AddComponent<BoxCollider>();
            box.size = new Vector3(2000f, 1f, 2000f);
            Object.DontDestroyOnLoad(s_floor);
        }

        [OneTimeTearDown]
        public void Remove()
        {
            if (s_floor != null) Object.Destroy(s_floor);
            s_floor = null;
        }
    }

    public class TestFloorTests
    {
        [UnityTest]
        public IEnumerator BasisPlayer_StandsOnTheTestFloor()
        {
            float until = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < until) yield return null;   // (longer than a fall to the floor from where it spawns)
            BasisLocalPlayer p = BasisLocalPlayer.Instance;
            if (p == null || p.PlayerSelf == null) Assert.Ignore("no Basis local player in this run");
            float y = p.PlayerSelf.position.y;
            Assert.GreaterOrEqual(y, TestFloor.Top - 0.5f, "Basis' player fell through the test floor");
            yield return new WaitForSecondsRealtime(1f);
            Assert.AreEqual(y, p.PlayerSelf.position.y, 0.05f, "and it does not keep falling");
        }
    }
}
