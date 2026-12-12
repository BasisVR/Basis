using System;
using System.Collections.Generic;
using System.Reflection;
using Basis.BasisUI;
using Basis.Scripts.BasisSdk;
using Cilbox;
using NUnit.Framework;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Basis.Tests.Sync
{
    [NoAutoStaticsCleanup]
    public sealed class BasisCilboxProtectedObjectsTests
    {
        static readonly Type Guard = typeof(CilboxBasisCommon).Assembly.GetType("Cilbox.CilboxProtectedObjects", true);
        readonly List<GameObject> hosts = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            LogAssert.ignoreFailingMessages = false;
            foreach (GameObject host in hosts)
            {
                if (host != null) UnityEngine.Object.DestroyImmediate(host);
            }
            hosts.Clear();
        }

        GameObject Host(string name)
        {
            GameObject host = new GameObject(name);
            hosts.Add(host);
            return host;
        }

        static void Invoke(string name, Type[] signature, params object[] arguments)
        {
            MethodInfo method = Guard.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic, null, signature, null);
            Assert.IsNotNull(method, $"CilboxProtectedObjects.{name} moved");
            try
            {
                method.Invoke(null, arguments);
            }
            catch (TargetInvocationException e)
            {
                throw e.InnerException;
            }
        }

        static void SetActive(GameObject target, bool value) => Invoke("SetActive", new[] { typeof(GameObject), typeof(bool) }, target, value);
        static void DestroyImmediate(UnityEngine.Object target) => Invoke("DestroyImmediate", new[] { typeof(UnityEngine.Object) }, target);

        static MethodInfo Resolved(CilboxBasisCommon box, Type declaringType, string name, params Type[] parameters)
        {
            SerializedTypeDescriptor[] descriptors = Array.ConvertAll(parameters, SerializedTypeDescriptorBuilder.FromNativeType);
            Assert.IsTrue(box.CheckMethodAllowed(out MethodInfo method, declaringType, name, descriptors, Array.Empty<SerializedTypeDescriptor>(), name), name);
            return method;
        }

        [Test]
        public void SetActiveAndDestroy_ResolveToTheGuard_InEveryBox()
        {
            foreach (Type boxType in new[] { typeof(CilboxSceneBasis), typeof(CilboxPropBasis), typeof(CilboxAvatarBasis) })
            {
                CilboxBasisCommon box = (CilboxBasisCommon)Host(boxType.Name).AddComponent(boxType);
                box.classes = new Dictionary<string, int>();
                box.usage = new CilboxUsage(box);
                Assert.AreEqual(Guard, Resolved(box, typeof(GameObject), nameof(GameObject.SetActive), typeof(bool))?.DeclaringType, boxType.Name);
                Assert.AreEqual(Guard, Resolved(box, typeof(UnityEngine.Object), nameof(UnityEngine.Object.Destroy), typeof(UnityEngine.Object))?.DeclaringType, boxType.Name);
                Assert.AreEqual(Guard, Resolved(box, typeof(UnityEngine.Object), nameof(UnityEngine.Object.Destroy), typeof(UnityEngine.Object), typeof(float))?.DeclaringType, boxType.Name);
                Assert.AreEqual(Guard, Resolved(box, typeof(UnityEngine.Object), nameof(UnityEngine.Object.DestroyImmediate), typeof(UnityEngine.Object))?.DeclaringType, boxType.Name);
            }
        }

        [Test]
        public void ContentObjects_CanBeSwitchedAndDestroyed()
        {
            GameObject prop = Host("Prop");
            prop.AddComponent<BasisProp>();
            GameObject part = new GameObject("Part");
            part.transform.SetParent(prop.transform, false);
            SetActive(part, false);
            Assert.IsFalse(part.activeSelf);
            SetActive(part, true);
            Assert.IsTrue(part.activeSelf);
            BoxCollider collider = part.AddComponent<BoxCollider>();
            DestroyImmediate(collider);
            Assert.IsTrue(collider == null);
            DestroyImmediate(part);
            Assert.IsTrue(part == null);
        }

        [Test]
        public void AvatarTransforms_StayAccessible_EvenUnderAPlayerRig()
        {
            if (UnityEngine.Object.FindAnyObjectByType<BasisScene>(FindObjectsInactive.Include) != null) Assert.Ignore("this test needs a scene without a world in it");
            GameObject rig = Host("Player rig");
            GameObject avatar = new GameObject("Avatar");
            avatar.transform.SetParent(rig.transform, false);
            avatar.AddComponent<BasisAvatar>();
            GameObject hips = new GameObject("Hips");
            hips.transform.SetParent(avatar.transform, false);
            GameObject hand = new GameObject("Hand");
            hand.transform.SetParent(hips.transform, false);

            SetActive(hand, false);
            Assert.IsFalse(hand.activeSelf, "a bone of the local avatar can be switched off");
            SetActive(hand, true);
            Assert.IsTrue(hand.activeSelf);
            SetActive(avatar, false);
            Assert.IsFalse(avatar.activeSelf, "the avatar root itself can be switched off");
            SetActive(avatar, true);
            BoxCollider collider = hips.AddComponent<BoxCollider>();
            DestroyImmediate(collider);
            Assert.IsTrue(collider == null, "avatar components can be destroyed");

            SetActive(rig, false);
            Assert.IsTrue(rig.activeSelf, "the rig holding the avatar is the player's, not the avatar's");

            GameObject remote = Host("Remote avatar");
            remote.AddComponent<BasisAvatar>();
            GameObject head = new GameObject("Head");
            head.transform.SetParent(remote.transform, false);
            SetActive(head, false);
            Assert.IsFalse(head.activeSelf, "a remote avatar outside any world scene is still the avatar's");
            DestroyImmediate(head);
            Assert.IsTrue(head == null);
        }

        [Test]
        public void ObjectsOutsideAnyContentOrWorld_AreRefused()
        {
            LogAssert.ignoreFailingMessages = true;
            GameObject framework = Host("Framework driver");
            if (UnityEngine.Object.FindAnyObjectByType<BasisScene>(FindObjectsInactive.Include) != null) Assert.Ignore("this test needs a scene without a world in it");
            SetActive(framework, false);
            Assert.IsTrue(framework.activeSelf, "an object with no content in a scene that is not a world belongs to Basis");
            BoxCollider collider = framework.AddComponent<BoxCollider>();
            DestroyImmediate(collider);
            Assert.IsFalse(collider == null, "its components cannot be destroyed either");
            DestroyImmediate(framework);
            Assert.IsFalse(framework == null);
            ScriptableObject asset = ScriptableObject.CreateInstance<ScriptableObject>();
            DestroyImmediate(asset);
            Assert.IsTrue(asset == null, "assets are not scene objects and keep the old behaviour");
            Assert.Throws<NullReferenceException>(() => SetActive(null, true));
        }

        const string Guarded = "CilboxGuardedMethod";

        static string Name(MethodInfo method) => method?.GetType().Name;

        static void ResetOwnerCaches()
        {
            Guard.GetField("sceneCount", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, 0);
            Guard.GetField("ownersFrame", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, -1);
        }

        static CilboxBasisCommon Box(GameObject host, Type boxType)
        {
            CilboxBasisCommon box = (CilboxBasisCommon)host.AddComponent(boxType);
            box.classes = new Dictionary<string, int>();
            box.usage = new CilboxUsage(box);
            return box;
        }

        static void Call(MethodInfo method, object target, params object[] arguments)
        {
            try
            {
                method.Invoke(target, arguments);
            }
            catch (TargetInvocationException e)
            {
                throw e.InnerException;
            }
        }

        static (Toggle toggle, Button button, int[] hits) Controls(GameObject root)
        {
            GameObject canvas = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas));
            canvas.transform.SetParent(root.transform, false);
            Toggle toggle = new GameObject("Allow Untrusted", typeof(RectTransform), typeof(Toggle)).GetComponent<Toggle>();
            toggle.transform.SetParent(canvas.transform, false);
            toggle.isOn = false;
            Button button = new GameObject("Allow", typeof(RectTransform), typeof(Button)).GetComponent<Button>();
            button.transform.SetParent(canvas.transform, false);
            int[] hits = new int[2];
            toggle.onValueChanged.AddListener(value => hits[0]++);
            button.onClick.AddListener(() => hits[1]++);
            return (toggle, button, hits);
        }

        [Test]
        public void UiMembers_ResolveToTheReceiverGuard_InEveryBox()
        {
            foreach (Type boxType in new[] { typeof(CilboxSceneBasis), typeof(CilboxPropBasis), typeof(CilboxAvatarBasis) })
            {
                CilboxBasisCommon box = Box(Host(boxType.Name), boxType);
                Assert.AreEqual(Guarded, Name(Resolved(box, typeof(Toggle), "set_isOn", typeof(bool))), boxType.Name);
                Assert.AreEqual(Guarded, Name(Resolved(box, typeof(Button), nameof(Button.OnSubmit), typeof(BaseEventData))), boxType.Name);
                Assert.AreEqual(Guarded, Name(Resolved(box, typeof(Button), nameof(Button.OnPointerClick), typeof(PointerEventData))), boxType.Name);
                Assert.AreEqual(Guarded, Name(Resolved(box, typeof(Transform), "set_localPosition", typeof(Vector3))), boxType.Name);
                Assert.AreEqual(Guarded, Name(Resolved(box, typeof(Behaviour), "set_enabled", typeof(bool))), boxType.Name);
                Assert.AreNotEqual(Guarded, Name(Resolved(box, typeof(Transform), "get_localPosition")), boxType.Name);
                Assert.AreNotEqual(Guarded, Name(Resolved(box, typeof(Toggle), "get_isOn")), boxType.Name);
                Assert.AreNotEqual(Guarded, Name(Resolved(box, typeof(Selectable), nameof(Selectable.IsInteractable))), boxType.Name);
                Assert.AreNotEqual(Guarded, Name(Resolved(box, typeof(Selectable), nameof(Selectable.FindSelectableOnUp))), boxType.Name);
                Assert.AreEqual(Guarded, Name(Resolved(box, typeof(Toggle), nameof(Toggle.SetIsOnWithoutNotify), typeof(bool))), boxType.Name);
                Assert.AreEqual(Guarded, Name(Resolved(box, typeof(Selectable), nameof(Selectable.Select))), boxType.Name);
            }
        }

        [Test]
        public void BasisMenus_CannotBeClickedOrMoved_EvenInsideAWorldScene()
        {
            LogAssert.ignoreFailingMessages = true;
            ResetOwnerCaches();
            Host("World").AddComponent<BasisScene>();
            CilboxBasisCommon box = Box(Host("Prop A"), typeof(CilboxPropBasis));
            MethodInfo isOn = Resolved(box, typeof(Toggle), "set_isOn", typeof(bool));
            MethodInfo submit = Resolved(box, typeof(Button), nameof(Button.OnSubmit), typeof(BaseEventData));
            MethodInfo move = Resolved(box, typeof(Transform), "set_localPosition", typeof(Vector3));
            MethodInfo enabled = Resolved(box, typeof(Behaviour), "set_enabled", typeof(bool));

            GameObject menu = Host("Basis Menu");
            menu.AddComponent<BasisMenuInstance>();
            (Toggle toggle, Button button, int[] hits) = Controls(menu);
            Call(isOn, toggle, true);
            Assert.IsFalse(toggle.isOn, "a script cannot switch a Basis menu toggle");
            Call(submit, button, new object[] { null });
            Assert.AreEqual(0, hits[0] + hits[1], "a script cannot press a Basis dialogue button");
            Call(move, button.transform, new Vector3(5f, 0f, 0f));
            Assert.AreEqual(Vector3.zero, button.transform.localPosition, "a script cannot move a Basis menu");
            Call(enabled, button, false);
            Assert.IsTrue(button.enabled, "a script cannot disable a Basis menu control");
            MethodInfo read = Resolved(box, typeof(Toggle), "get_isOn");
            toggle.isOn = true;
            Assert.AreEqual(true, read.Invoke(toggle, null), "a script can still read a Basis menu");
        }

        [Test]
        public void ContentAndWorldUi_StillWorks()
        {
            ResetOwnerCaches();
            Host("World").AddComponent<BasisScene>();
            CilboxBasisCommon box = Box(Host("Prop A"), typeof(CilboxPropBasis));
            MethodInfo isOn = Resolved(box, typeof(Toggle), "set_isOn", typeof(bool));
            MethodInfo click = Resolved(box, typeof(Button), nameof(Button.OnPointerClick), typeof(PointerEventData));
            MethodInfo move = Resolved(box, typeof(Transform), "set_localPosition", typeof(Vector3));

            GameObject prop = Host("Prop UI");
            prop.AddComponent<BasisProp>();
            GameObject worldUi = Host("World UI");
            foreach (GameObject root in new[] { prop, worldUi })
            {
                (Toggle toggle, Button button, int[] hits) = Controls(root);
                Call(isOn, toggle, true);
                Assert.IsTrue(toggle.isOn, root.name);
                Call(click, button, new PointerEventData(null) { button = PointerEventData.InputButton.Left });
                Assert.AreEqual(2, hits[0] + hits[1], root.name);
                Call(move, button.transform, new Vector3(5f, 0f, 0f));
                Assert.AreEqual(5f, button.transform.localPosition.x, root.name);
            }
        }

        [Test]
        public void HostUiOutsideAWorld_IsRefused_ButItsTransformsKeepTheOldRules()
        {
            LogAssert.ignoreFailingMessages = true;
            ResetOwnerCaches();
            if (UnityEngine.Object.FindAnyObjectByType<BasisScene>(FindObjectsInactive.Include) != null) Assert.Ignore("this test needs a scene without a world in it");
            CilboxBasisCommon box = Box(Host("Prop A"), typeof(CilboxPropBasis));
            MethodInfo isOn = Resolved(box, typeof(Toggle), "set_isOn", typeof(bool));
            MethodInfo move = Resolved(box, typeof(Transform), "set_localPosition", typeof(Vector3));
            (Toggle toggle, Button button, int[] hits) = Controls(Host("Nameplate"));
            Call(isOn, toggle, true);
            Assert.IsFalse(toggle.isOn, "UI that belongs to no content and no world is Basis's");
            Call(move, button.transform, new Vector3(5f, 0f, 0f));
            Assert.AreEqual(5f, button.transform.localPosition.x, "only Basis menus guard their transforms");
        }
    }
}
