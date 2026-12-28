using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using Basis.Scripts.BasisSdk;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Events;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Basis.Tests.Sync
{
    public sealed class BasisContentReferenceTests
    {
        const string Settings = "Packages/com.basis.sdk/Settings/";
        readonly List<UnityEngine.Object> made = new List<UnityEngine.Object>();
        BundledContentHolder before;
        string folder;

        [SetUp]
        public void SetUp()
        {
            before = BundledContentHolder.Instance;
            BundledContentHolder holder = Make("holder").AddComponent<BundledContentHolder>();
            holder.AvatarScriptSelector = AssetDatabase.LoadAssetAtPath<ContentPoliceSelector>(Settings + "AvatarContentPoliceSelector.asset");
            holder.PropScriptSelector = AssetDatabase.LoadAssetAtPath<ContentPoliceSelector>(Settings + "PropContentPoliceSelector.asset");
            holder.WorldScriptSelector = AssetDatabase.LoadAssetAtPath<ContentPoliceSelector>(Settings + "SceneContentPoliceSelector.asset");
            BundledContentHolder.Instance = holder;
            string name = "ContentReferenceTests" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", name);
            folder = "Assets/" + name;
        }

        [TearDown]
        public void TearDown()
        {
            BundledContentHolder.Instance = before;
            foreach (UnityEngine.Object item in made)
            {
                if (item != null)
                {
                    UnityEngine.Object.DestroyImmediate(item);
                }
            }
            made.Clear();
            AssetDatabase.DeleteAsset(folder);
        }

        GameObject Make(string name)
        {
            GameObject item = new GameObject(name);
            made.Add(item);
            return item;
        }

        GameObject Prefab(GameObject source) => PrefabUtility.SaveAsPrefabAsset(source, folder + "/" + source.name + ".prefab");

        GameObject Load(GameObject content, BundledContentHolder.Selector selector)
        {
            GameObject off = Make("off");
            off.SetActive(false);
            ChecksRequired checks = new ChecksRequired(true, false, false, false) { ScrubPersistentUnityEvents = true };
            GameObject loaded = ContentPoliceControl.ContentControl(off, content, checks, Vector3.zero, Quaternion.identity, false, Vector3.one, selector);
            made.Add(loaded);
            return loaded;
        }

        static UnityEventCallState StateOf(UnityEventBase evt) => evt.GetPersistentListenerState(0);

        [Test]
        public void APrefabCopiedByAPlayerManager_KeepsOnlyApprovedComponents()
        {
            GameObject player = Make("player");
            player.AddComponent<Light>();
            player.AddComponent<BundledContentHolder>();
            GameObject manager = Make("manager");
            Type managerType = Type.GetType("UnityEngine.InputSystem.PlayerInputManager, Unity.InputSystem", true);
            FieldInfo field = managerType.GetField("m_PlayerPrefab", BindingFlags.NonPublic | BindingFlags.Instance);
            GameObject prefab = Prefab(player);
            field.SetValue(manager.AddComponent(managerType), prefab);

            LogAssert.Expect(LogType.Error, new Regex("BundledContentHolder is not approved"));
            GameObject loaded = Load(manager, BundledContentHolder.Selector.World);
            GameObject prepared = (GameObject)field.GetValue(loaded.GetComponent(managerType));
            Assert.IsTrue(prepared != null);
            GameObject copy = UnityEngine.Object.Instantiate(prepared);
            made.Add(copy);
            Assert.IsTrue(copy.activeInHierarchy);
            Assert.IsNotNull(copy.GetComponent<Light>());
            Assert.IsNull(copy.GetComponent<BundledContentHolder>());
            Assert.IsNotNull(prefab.GetComponent<BundledContentHolder>(), "the prefab itself is not changed");
        }

        [Test]
        public void AnInSceneTemplate_StaysTheSameObject()
        {
            GameObject host = Make("dropdown");
            GameObject template = new GameObject("template", typeof(RectTransform));
            template.transform.SetParent(host.transform);
            host.AddComponent<Dropdown>().template = (RectTransform)template.transform;
            GameObject loaded = Load(host, BundledContentHolder.Selector.Prop);
            Assert.AreSame(loaded.transform.GetChild(0), loaded.GetComponent<Dropdown>().template);
            Assert.AreEqual(1, loaded.transform.childCount);
        }

        [Test]
        public void AStoredCallByName_IsJudgedLikeADirectCall(
            [Values("SendMessage", "SendMessageUpwards", "BroadcastMessage")] string method,
            [Values("Anything", "SetActive", "OpenURL", "LoadLocalPath", "OpenPreparedUrl", "<Open>b__0")] string named)
        {
            bool kept = named == "Anything" || named == "SetActive";
            GameObject host = Make("button");
            Button button = host.AddComponent<Button>();
            MethodInfo call = typeof(Component).GetMethod(method, new[] { typeof(string) });
            UnityEventTools.AddStringPersistentListener(button.onClick, (UnityAction<string>)Delegate.CreateDelegate(typeof(UnityAction<string>), host.transform, call), named);
            Assert.AreEqual(kept, StateOf(Load(host, BundledContentHolder.Selector.Prop).GetComponent<Button>().onClick) != UnityEventCallState.Off);
        }

        [TestCase("LoadUrl", "https://content.example.test/a.mp4", false)]
        [TestCase("LoadUrl", "C:/folder/a.mp4", true)]
        [TestCase("LoadLocalPath", "a.mp4", true)]
        [TestCase("OpenPreparedUrl", "https://content.example.test/a.mp4", true)]
        [TestCase("<Open>b__0", "https://content.example.test/a.mp4", true)]
        [TestCase("Log", "/// EYES ///", false)]
        [TestCase("set_text", "C:/some text", false)]
        [TestCase("set_url", "//host/share/a.mp4", true)]
        [TestCase("SetTrigger", "Open", false)]
        [TestCase("SetTrigger", "/Open", false)]
        [TestCase("SendMessage", "", false)]
        [TestCase("SendMessage", "Toggle", false)]
        [TestCase("SendMessage", "Quit", true)]
        [TestCase("StartCoroutine", "FadeOut", false)]
        [TestCase("StartCoroutine", "LoadLocalPath", true)]
        [TestCase("", null, true)]
        [TestCase("Toggle", null, false)]
        public void TheRulesOfStoredCalls(string method, string text, bool blocked)
        {
            Assert.AreEqual(blocked, BasisEventCallRules.BlocksCall(method, text));
        }

        [TestCase("hello", true)]
        [TestCase("/slash text", true)]
        [TestCase("C:/some text", true)]
        public void AStoredText_IsShownAsItIs(string text, bool kept)
        {
            GameObject host = Make("button");
            Button button = host.AddComponent<Button>();
            Text label = new GameObject("label", typeof(RectTransform)).AddComponent<Text>();
            label.transform.SetParent(host.transform);
            UnityEventTools.AddStringPersistentListener(button.onClick, (UnityAction<string>)Delegate.CreateDelegate(typeof(UnityAction<string>), label, typeof(Text).GetProperty("text").GetSetMethod()), text);
            Button loaded = Load(host, BundledContentHolder.Selector.Prop).GetComponent<Button>();
            Assert.AreEqual(kept, StateOf(loaded.onClick) != UnityEventCallState.Off);
        }
    }
}
