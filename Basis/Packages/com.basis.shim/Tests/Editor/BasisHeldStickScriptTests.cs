using Basis.BasisUI;
using Basis.Scripts.BasisSdk.Interactions;
using Basis.Scripts.TransformBinders.BoneControl;
using Basis.Shims;
using Cilbox;
using NUnit.Framework;
using UnityEngine;

namespace Basis.Tests.Sync
{
    /// <summary>A held object whose own script reads the stick of the holding hand keeps that stick; other scripts change nothing.</summary>
    public sealed class BasisHeldStickScriptTests : BasisCilboxGateRig
    {
        private static readonly System.Reflection.FieldInfo LeftToScript = typeof(BasisPickupInteractable).GetField("_stickIsScripts", Internal);

        [SetUp]
        public void SetUp()
        {
            Assert.IsNotNull(LeftToScript, "BasisPickupInteractable._stickIsScripts was renamed; this test needs updating.");
        }

        [TearDown]
        public void TearDown()
        {
            BasisPanelJoystickBind.Held(BasisBoneTrackedRole.RightHand).GiveBack();
        }

        private static GameObject Child(GameObject parent, string name)
        {
            GameObject child = new GameObject(name);
            child.transform.SetParent(parent.transform);
            return child;
        }

        private static CilboxProxy Script(GameObject on, CilboxBasisCommon box)
        {
            CilboxProxy proxy = on.AddComponent<CilboxProxy>();
            proxy.box = box;
            return proxy;
        }

        private static BasisPickupInteractable HoldAway(GameObject on)
        {
            on.SetActive(false);
            BasisPickupInteractable pickup = on.AddComponent<BasisPickupInteractable>();
            BasisPanelJoystickBind.HeldPush(BasisBoneTrackedRole.RightHand, pickup, Vector2.zero);
            return pickup;
        }

        [Test]
        public void InAWorldOnlyTheScriptsOnTheHeldObjectCount()
        {
            CilboxBasisCommon box = Box(typeof(CilboxSceneBasis));
            CilboxProxy flight = Script(Child(box.gameObject, "Flight"), box);
            GameObject gun = Child(box.gameObject, "Gun");
            CilboxProxy barrel = Script(Child(gun, "Barrel"), box);
            BasisPickupInteractable plain = HoldAway(Child(box.gameObject, "Ball"));
            Run(box);

            BasisControllerInputShim.GetStick(BasisControllerHand.Right);
            Assert.That(LeftToScript.GetValue(plain), Is.False);

            BasisPickupInteractable scripted = HoldAway(gun);
            BasisLocalInputShim.GetStick(flight, BasisControllerHand.Right);
            BasisLocalInputShim.GetStick(barrel, BasisControllerHand.Left);
            BasisControllerInputShim.GetTrigger(BasisControllerHand.Right);
            Assert.That(LeftToScript.GetValue(scripted), Is.False);
            BasisLocalInputShim.GetStick(barrel, BasisControllerHand.Right);
            Assert.That(LeftToScript.GetValue(scripted), Is.True);
        }

        [Test]
        public void AReadWithoutANameCountsWhileTheBoxOfTheObjectsScriptRuns()
        {
            CilboxBasisCommon box = Box(typeof(CilboxSceneBasis));
            GameObject gun = Child(box.gameObject, "Gun");
            Script(gun, box);
            BasisPickupInteractable scripted = HoldAway(gun);
            BasisControllerInputShim.GetStick(BasisControllerHand.Right);
            Assert.That(LeftToScript.GetValue(scripted), Is.False);
            Run(box);
            BasisControllerInputShim.GetStick(BasisControllerHand.Right);
            Assert.That(LeftToScript.GetValue(scripted), Is.True);
        }
    }
}
