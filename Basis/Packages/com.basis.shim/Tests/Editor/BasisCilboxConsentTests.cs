using System;
using System.Collections.Generic;
using System.Reflection;
using Basis.BasisUI;
using Basis.Scripts.Settings;
using Cilbox;
using NUnit.Framework;
using UnityEngine;

namespace Basis.Tests.Sync
{
    public sealed class BasisCilboxConsentTests
    {
        const string WebRequest = "UnityEngine.Networking.UnityWebRequest";
        const string Grantable = "UnityEngine.Microphone";
        const BindingFlags Internal = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        readonly List<GameObject> hosts = new List<GameObject>();
        bool untrustedBefore;
        BundledContentHolder holderBefore;

        [SetUp]
        public void SetUp()
        {
            untrustedBefore = BasisSettingsDefaults.AllowUntrustedScriptPermissions.RawValue;
            BasisSettingsDefaults.AllowUntrustedScriptPermissions.RawValue = true;
            holderBefore = BundledContentHolder.Instance;
            GameObject host = new GameObject("approved lists");
            hosts.Add(host);
            BundledContentHolder holder = host.AddComponent<BundledContentHolder>();
            const string Settings = "Packages/com.basis.sdk/Settings/";
            holder.AvatarScriptSelector = UnityEditor.AssetDatabase.LoadAssetAtPath<ContentPoliceSelector>(Settings + "AvatarContentPoliceSelector.asset");
            holder.PropScriptSelector = UnityEditor.AssetDatabase.LoadAssetAtPath<ContentPoliceSelector>(Settings + "PropContentPoliceSelector.asset");
            holder.WorldScriptSelector = UnityEditor.AssetDatabase.LoadAssetAtPath<ContentPoliceSelector>(Settings + "SceneContentPoliceSelector.asset");
            holder.SystemScriptSelector = UnityEditor.AssetDatabase.LoadAssetAtPath<ContentPoliceSelector>(Settings + "SystemContentPoliceSelector.asset");
            BundledContentHolder.Instance = holder;
        }

        [TearDown]
        public void TearDown()
        {
            BasisSettingsDefaults.AllowUntrustedScriptPermissions.RawValue = untrustedBefore;
            BundledContentHolder.Instance = holderBefore;
            foreach (GameObject host in hosts)
            {
                if (host != null) UnityEngine.Object.DestroyImmediate(host);
            }
            hosts.Clear();
        }

        T AddBox<T>() where T : CilboxBasisCommon
        {
            GameObject host = new GameObject(typeof(T).Name + " consent test");
            hosts.Add(host);
            T box = host.AddComponent<T>();
            box.classes = new Dictionary<string, int>();
            return box;
        }

        static FieldInfo Field(string name, BindingFlags flags = Internal)
        {
            FieldInfo field = typeof(CilboxBasisCommon).GetField(name, flags);
            Assert.IsNotNull(field, $"CilboxBasisCommon.{name} moved; this test cannot drive consent.");
            return field;
        }

        static void Grant(CilboxBasisCommon box, params string[] items)
        {
            FieldInfo state = Field("consentState");
            state.SetValue(box, Enum.Parse(state.FieldType, "Allowed"));
            Field("consentGranted").SetValue(box, new HashSet<string>(items, StringComparer.Ordinal));
        }

        static object BeginScan(CilboxBasisCommon box)
        {
            FieldInfo scanField = Field("consentScan");
            object scan = Activator.CreateInstance(scanField.FieldType, true);
            scanField.SetValue(box, scan);
            return scan;
        }

        static SortedSet<string> Set(object scan, string name)
        {
            return (SortedSet<string>)scan.GetType().GetField(name, Internal).GetValue(scan);
        }

        static bool Allowed(CilboxBasisCommon box, Type declaringType, string name, string signature = null)
        {
            return box.CheckMethodAllowed(out _, declaringType, name, Array.Empty<SerializedTypeDescriptor>(), Array.Empty<SerializedTypeDescriptor>(), signature ?? name);
        }

        static bool AllowedWith(CilboxBasisCommon box, Type declaringType, string name, params Type[] parameters)
        {
            SerializedTypeDescriptor[] descriptors = Array.ConvertAll(parameters, SerializedTypeDescriptorBuilder.FromNativeType);
            return box.CheckMethodAllowed(out _, declaringType, name, descriptors, Array.Empty<SerializedTypeDescriptor>(), name);
        }

        [Test]
        public void WithoutConsent_TheDefaultWhitelistIsUnchanged()
        {
            CilboxPropBasis prop = AddBox<CilboxPropBasis>();
            Assert.IsFalse(prop.CheckTypeAllowed(WebRequest));
            Assert.IsTrue(prop.CheckTypeAllowed("UnityEngine.Transform"));
            Assert.IsFalse(Allowed(prop, typeof(GameObject), nameof(GameObject.AddComponent)));
            Assert.IsFalse(prop.CheckFieldAllowed("BasisMediaPlayer", "allowLocalAddresses"));
        }

        [Test]
        public void TheDryRun_RecordsEverythingBeyondTheWhitelist_AndKeepsGoing()
        {
            CilboxSceneBasis scene = AddBox<CilboxSceneBasis>();
            object scan = BeginScan(scene);
            try
            {
                Assert.IsTrue(scene.CheckTypeAllowed(Grantable));
                Assert.IsTrue(scene.CheckTypeAllowed(WebRequest));
                Assert.IsTrue(scene.CheckTypeAllowed("System.IO.File"));
                Assert.IsTrue(Allowed(scene, typeof(GameObject), nameof(GameObject.AddComponent)));
                Assert.IsTrue(scene.CheckTypeAllowed("System.IntPtr"));
                Assert.IsTrue(scene.CheckTypeAllowed(typeof(byte).MakePointerType()));
                Assert.IsTrue(Allowed(scene, typeof(GameObject), nameof(GameObject.SetActive), "Void SetActive(Byte*)"));
                Assert.IsTrue(scene.CheckTypeAllowed("UnityEngine.Transform"));
            }
            finally
            {
                Field("consentScan").SetValue(scene, null);
            }

            CollectionAssert.AreEquivalent(new[] { "Type:" + Grantable, "Method:UnityEngine.GameObject.AddComponent" }, Set(scan, "Items"));
            CollectionAssert.AreEquivalent(new[] { "Type:System.IntPtr", "Type:System.Byte*", "Method:UnityEngine.GameObject.SetActive", "Type:" + WebRequest, "Type:System.IO.File" }, Set(scan, "Blocked"));
        }

        [Test]
        public void Consent_OpensExactlyWhatWasApproved()
        {
            CilboxPropBasis prop = AddBox<CilboxPropBasis>();
            Grant(prop, "Type:" + Grantable, "Method:UnityEngine.GameObject.AddComponent");

            Assert.IsTrue(prop.CheckTypeAllowed(Grantable));
            Assert.IsTrue(Allowed(prop, typeof(GameObject), nameof(GameObject.AddComponent)));
            Assert.IsFalse(prop.CheckTypeAllowed("System.IO.File"));
            Assert.IsFalse(Allowed(prop, typeof(GameObject), nameof(GameObject.SendMessage)));
            Assert.IsFalse(prop.CheckFieldAllowed(Grantable, "devices"));

            CilboxPropBasis other = AddBox<CilboxPropBasis>();
            Assert.IsFalse(other.CheckTypeAllowed(Grantable));
        }

        [Test]
        public void AllowUntrustedPermissions_IsOffByDefault_OnEveryPlatform()
        {
            BasisPlatformDefault<bool> defaults = BasisSettingsDefaults.AllowUntrustedScriptPermissions.DefaultValue;
            Assert.IsFalse(defaults.GetDefault());
            Assert.IsFalse(defaults.windows);
            Assert.IsFalse(defaults.android);
            Assert.IsFalse(defaults.ios);
            Assert.IsFalse(defaults.linux);
            Assert.IsFalse(defaults.other);
        }

        [Test]
        public void WhileUntrustedPermissionsAreOff_AGrantOpensNothing()
        {
            CilboxPropBasis prop = AddBox<CilboxPropBasis>();
            Grant(prop, "Type:" + Grantable, "Method:UnityEngine.GameObject.AddComponent");

            BasisSettingsDefaults.AllowUntrustedScriptPermissions.RawValue = false;
            Assert.IsFalse(prop.CheckTypeAllowed(Grantable));
            Assert.IsFalse(Allowed(prop, typeof(GameObject), nameof(GameObject.AddComponent)));
            Assert.IsTrue(prop.CheckTypeAllowed("UnityEngine.Transform"));

            BasisSettingsDefaults.AllowUntrustedScriptPermissions.RawValue = true;
            Assert.IsTrue(prop.CheckTypeAllowed(Grantable));
        }

        [Test]
        public void Saves_AreAskedFor_AndWork_WithUntrustedPermissionsOff()
        {
            const string save = "Method:Basis.Shims.BasisSaveShim.Save";
            BasisSettingsDefaults.AllowUntrustedScriptPermissions.RawValue = false;
            Assert.IsTrue(BasisCilboxPermissions.CanAsk(new[] { save, "Method:Basis.Shims.BasisSaveShim.LoadReadOnly" }));
            Assert.IsFalse(BasisCilboxPermissions.CanAsk(new[] { save, "Type:" + Grantable }), "anything else in the request still needs untrusted permissions");
            Assert.IsFalse(BasisCilboxPermissions.CanAsk(Array.Empty<string>()));

            CilboxPropBasis prop = AddBox<CilboxPropBasis>();
            Grant(prop, save, "Type:" + Grantable);
            MethodInfo permits = typeof(CilboxBasisCommon).Assembly.GetType("Cilbox.CilboxBasisConsent", true).GetMethod("Permits", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsTrue((bool)permits.Invoke(null, new object[] { prop, save }));
            Assert.IsFalse((bool)permits.Invoke(null, new object[] { prop, "Type:" + Grantable }));
            Assert.IsFalse(prop.CheckTypeAllowed(Grantable));

            BasisSettingsDefaults.AllowUntrustedScriptPermissions.RawValue = true;
            Assert.IsTrue(BasisCilboxPermissions.CanAsk(new[] { "Type:" + Grantable }));
        }

        [Test]
        public void TurningUntrustedPermissionsOff_KeepsScriptsGrantedOnlySaves()
        {
            CilboxPropBasis saves = AddBox<CilboxPropBasis>();
            Grant(saves, "Method:Basis.Shims.BasisSaveShim.Save", "Method:Basis.Shims.BasisSaveShim.Load");
            CilboxPropBasis mixed = AddBox<CilboxPropBasis>();
            Grant(mixed, "Method:Basis.Shims.BasisSaveShim.Save", "Type:" + Grantable);
            BasisSettingsDefaults.AllowUntrustedScriptPermissions.RawValue = false;
            MethodInfo disallow = typeof(CilboxBasisCommon).Assembly.GetType("Cilbox.CilboxBasisConsent", true).GetMethod("Disallow", BindingFlags.Static | BindingFlags.NonPublic);
            disallow.Invoke(null, null);

            Assert.IsFalse(saves.disabled);
            Assert.AreEqual("Allowed", Field("consentState").GetValue(saves).ToString());
            Assert.IsTrue(mixed.disabled);
        }

        [Test]
        public void TurningUntrustedPermissionsOff_StopsOnlyScriptsThatWereGranted()
        {
            int raised = 0;
            Action onDisabled = () => raised++;
            BasisCilboxPermissions.OnUntrustedDisabled += onDisabled;
            try
            {
                BasisCilboxPermissions.UntrustedChanged(true);
                Assert.AreEqual(0, raised);
                BasisCilboxPermissions.UntrustedChanged(false);
                Assert.AreEqual(1, raised);
            }
            finally
            {
                BasisCilboxPermissions.OnUntrustedDisabled -= onDisabled;
            }

            CilboxPropBasis granted = AddBox<CilboxPropBasis>();
            Grant(granted, "Type:" + Grantable);
            CilboxPropBasis plain = AddBox<CilboxPropBasis>();
            BasisSettingsDefaults.AllowUntrustedScriptPermissions.RawValue = false;
            MethodInfo disallow = typeof(CilboxBasisCommon).Assembly.GetType("Cilbox.CilboxBasisConsent", true).GetMethod("Disallow", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(disallow, "CilboxBasisConsent.Disallow moved; this test cannot switch untrusted permissions off.");
            disallow.Invoke(null, null);

            Assert.IsTrue(granted.disabled);
            Assert.AreEqual("Denied", Field("consentState").GetValue(granted).ToString());
            Assert.IsNull(Field("consentGranted").GetValue(granted));
            Assert.IsFalse(plain.disabled);

            BasisSettingsDefaults.AllowUntrustedScriptPermissions.RawValue = true;
            Assert.IsFalse(granted.CheckTypeAllowed(Grantable));
        }

        [Test]
        public void TheFloor_NeverOpens_EvenWhenSomethingClaimsItWasApproved()
        {
            CilboxSceneBasis scene = AddBox<CilboxSceneBasis>();
            Grant(scene,
                "Type:System.IntPtr",
                "Type:System.Runtime.InteropServices.Marshal",
                "Type:System.Runtime.CompilerServices.Unsafe",
                "Type:System.Byte*",
                "Method:UnityEngine.GameObject.SetActive",
                "Method:Unity.Collections.NativeArray.get_Item",
                "Method:Unity.Collections.NativeArray.set_Item");

            Assert.IsFalse(scene.CheckTypeAllowed("System.IntPtr"));
            Assert.IsFalse(scene.CheckTypeAllowed("System.Runtime.InteropServices.Marshal"));
            Assert.IsFalse(scene.CheckTypeAllowed("System.Runtime.CompilerServices.Unsafe"));
            Assert.IsFalse(scene.CheckTypeAllowed(typeof(byte).MakePointerType()));
            Assert.IsFalse(Allowed(scene, typeof(GameObject), nameof(GameObject.SetActive), "Void SetActive(Byte*)"));
            Assert.IsTrue(Allowed(scene, typeof(Unity.Collections.NativeArray<byte>), "get_Item"), "the read is replaced by one that checks its index");
            Assert.IsFalse(Allowed(scene, typeof(Unity.Collections.NativeArray<byte>), "set_Item"));
            Assert.IsTrue(Allowed(scene, typeof(Unity.Collections.NativeArray<byte>), "get_Length"));
        }

        [Test]
        public void DiskReflectionAndCodeLoading_StayClosed_EvenWhenApproved()
        {
            string[] types =
            {
                "System.IO.File", "System.IO.Directory", "System.IO.DriveInfo", "System.IO.Path", "System.IO.FileStream", "System.IO.StreamReader",
                "System.Reflection.Assembly", "System.Reflection.MethodInfo", "System.Reflection.Emit.DynamicMethod",
                "System.Diagnostics.Process", "System.Net.Sockets.Socket", "System.Net.WebClient", "UnityEngine.Networking.UnityWebRequest",
                "System.Activator", "System.AppDomain", "Microsoft.Win32.Registry", "System.Runtime.InteropServices.SafeHandle",
                "UnityEngine.PlayerPrefs", "UnityEngine.AssetBundle", "UnityEngine.Windows.File", "Unity.IO.LowLevel.Unsafe.AsyncReadManager",
                "Unity.Collections.LowLevel.Unsafe.UnsafeUtility", "Newtonsoft.Json.JsonConvert", "System.Xml.XmlDocument",
                "BasisIOManagement", "Basis.Scripts.Common.BasisDataStore", "BasisNetworkClient.BasisDIDAuthIdentityClient", "Basis.Scripts.Common.BasisLocks",
            };
            foreach (Type boxType in new[] { typeof(CilboxPropBasis), typeof(CilboxSceneBasis), typeof(CilboxAvatarBasis) })
            {
                GameObject host = new GameObject(boxType.Name + " floor test");
                hosts.Add(host);
                CilboxBasisCommon box = (CilboxBasisCommon)host.AddComponent(boxType);
                box.classes = new Dictionary<string, int>();
                List<string> grants = new List<string>();
                foreach (string type in types)
                {
                    grants.Add("Type:" + type);
                }
                grants.Add("Type:System.Type");
                grants.Add("Type:System.Environment");
                grants.Add("Method:System.Type.GetMethod");
                grants.Add("Method:System.Type.InvokeMember");
                grants.Add("Method:System.Type.GetType");
                grants.Add("Method:System.Delegate.DynamicInvoke");
                grants.Add("Method:System.Environment.GetEnvironmentVariable");
                grants.Add("Method:UnityEngine.Application.get_persistentDataPath");
                grants.Add("Method:UnityEngine.ScreenCapture.CaptureScreenshot");
                grants.Add("Method:System.Environment.get_TickCount");
                Grant(box, grants.ToArray());

                foreach (string type in types)
                {
                    Assert.IsFalse(box.CheckTypeAllowed(type), boxType.Name + " " + type);
                }
                Assert.IsTrue(box.CheckTypeAllowed("System.Type"), boxType.Name + ": the grant itself did not take, so the refusals prove nothing.");
                Assert.IsFalse(AllowedWith(box, typeof(Type), nameof(Type.GetMethod), typeof(string)), boxType.Name);
                Assert.IsFalse(AllowedWith(box, typeof(Type), nameof(Type.GetType), typeof(string)), boxType.Name);
                Assert.IsFalse(Allowed(box, typeof(Type), nameof(Type.InvokeMember)), boxType.Name);
                Assert.IsFalse(Allowed(box, typeof(Delegate), nameof(Delegate.DynamicInvoke)), boxType.Name);
                Assert.IsFalse(AllowedWith(box, typeof(Environment), nameof(Environment.GetEnvironmentVariable), typeof(string)), boxType.Name);
                Assert.IsFalse(Allowed(box, typeof(Application), "get_persistentDataPath"), boxType.Name);
                Assert.IsFalse(AllowedWith(box, typeof(ScreenCapture), nameof(ScreenCapture.CaptureScreenshot), typeof(string)), boxType.Name);
                Assert.IsTrue(Allowed(box, typeof(Environment), "get_TickCount"), boxType.Name);
            }
        }

        static Type Client(string name)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type type = assembly.GetType(name, false);
                if (type != null)
                {
                    return type;
                }
            }
            Assert.Fail(name + " moved.");
            return null;
        }

        static bool ClientType(Type type) => (bool)typeof(CilboxBasisCommon).GetMethod("ClientType", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { type });

        CilboxBasisCommon GrantedBox(Type boxType, params string[] items)
        {
            GameObject host = new GameObject(boxType.Name + " client test");
            hosts.Add(host);
            CilboxBasisCommon box = (CilboxBasisCommon)host.AddComponent(boxType);
            box.classes = new Dictionary<string, int>();
            Grant(box, items);
            return box;
        }

        static readonly Type[] ScriptBoxes = { typeof(CilboxPropBasis), typeof(CilboxSceneBasis), typeof(CilboxAvatarBasis) };

        [Test]
        public void ClientClasses_StayWithTheClient_EvenWithConsent()
        {
            string[] names =
            {
                "Basis.Scripts.UI.UI_Panels.BasisDataStoreItemKeys",
                "Basis.Scripts.UI.UI_Panels.BasisDataStoreItemKeys+ItemKey",
                "Basis.Scripts.Networking.SavedServerStore",
                "Basis.Scripts.Networking.BasisAppRelaunch",
                "Basis.Scripts.Addressable_Driver.Resource.AddressableResourceProcess",
                "Basis.Capture.BasisCapturePack",
                "Basis.BasisGifRecorderSession",
                "Basis.BasisVideoRecorderSession",
                "Basis.ImagePickup.BasisImagePickupManager",
                "Basis.BasisUI.BasisTrustedUrls",
                "BasisMediaClipShare",
                "BasisCacheFiles",
                "BasisLoadableBundle",
                "BasisNetworkModeration",
            };
            foreach (Type boxType in ScriptBoxes)
            {
                CilboxBasisCommon box = GrantedBox(boxType, Array.ConvertAll(names, name => "Type:" + name));
                foreach (string name in names)
                {
                    Assert.IsFalse(box.CheckTypeAllowed(Client(name)), boxType.Name + " " + name);
                    Assert.IsFalse(box.CheckTypeAllowed(Client(name).MakeArrayType()), boxType.Name + " " + name + "[]");
                }
            }
        }

        [Test]
        public void AMemberOfAClientClass_StaysWithTheClient_AlsoThroughADerivedType()
        {
            Type moderation = Client("BasisNetworkModeration"), bundle = Client("BasisLoadableBundle");
            foreach (Type boxType in ScriptBoxes)
            {
                CilboxBasisCommon box = GrantedBox(boxType, "Method:BasisNetworkModeration.LocalPlayerIsModerator", "Field:BasisLoadableBundle.UnlockPassword", "Type:Basis.Tests.Sync.BasisCilboxConsentTests+DerivedBundle", "Method:Basis.Tests.Sync.BasisCilboxConsentTests+DerivedBundle.ToString");
                Assert.IsFalse(Allowed(box, moderation, "LocalPlayerIsModerator"), boxType.Name);
                Assert.IsFalse(box.CheckFieldAllowed(bundle, "UnlockPassword"), boxType.Name);
                Assert.IsFalse(box.CheckFieldAllowed(typeof(DerivedBundle), "UnlockPassword"), boxType.Name);
                Assert.IsFalse(box.CheckTypeAllowed(typeof(DerivedBundle)), boxType.Name);
            }
        }

        public sealed class DerivedBundle : BasisLoadableBundle
        {
        }

        [Test]
        public void WhitelistedClientTypes_StayAvailable()
        {
            const BindingFlags Lists = BindingFlags.Static | BindingFlags.NonPublic;
            HashSet<string> common = (HashSet<string>)Field("commonWhiteListType", Lists).GetValue(null);
            Assert.Greater(common.Count, 100);
            int client = 0;
            foreach (Type boxType in ScriptBoxes)
            {
                CilboxBasisCommon box = GrantedBox(boxType);
                List<string> allowed = new List<string>(common);
                allowed.AddRange((HashSet<string>)boxType.GetField("extraWhiteListType", Lists).GetValue(null));
                foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    foreach (string name in allowed)
                    {
                        Type type = name.IndexOf('*') < 0 ? assembly.GetType(name, false) : null;
                        if (type == null || !ClientType(type))
                        {
                            continue;
                        }
                        client++;
                        Assert.IsTrue(box.CheckTypeAllowed(type), boxType.Name + " " + name);
                    }
                }
            }
            Assert.Greater(client, 30);
        }

        [Test]
        public void EnginePartsWithAPathOfTheirOwn_AreNotForScripts()
        {
            Type json = typeof(JsonUtility), fonts = Client("TMPro.TMP_FontAsset"), trace = Client("UnityEngine.InputSystem.LowLevel.InputEventTrace"), addressables = Client("UnityEngine.AddressableAssets.Addressables");
            foreach (Type boxType in ScriptBoxes)
            {
                CilboxBasisCommon box = GrantedBox(boxType, "Type:UnityEngine.JsonUtility", "Method:UnityEngine.JsonUtility.ToJson", "Method:UnityEngine.JsonUtility.FromJsonOverwrite", "Method:UnityEngine.JsonUtility.FromJson",
                    "Type:UnityEngine.Font", "Method:UnityEngine.Font..ctor", "Type:TMPro.TMP_FontAsset", "Method:TMPro.TMP_FontAsset.CreateFontAsset",
                    "Type:UnityEngine.InputSystem.LowLevel.InputEventTrace", "Method:UnityEngine.InputSystem.LowLevel.InputEventTrace.WriteTo", "Method:UnityEngine.InputSystem.LowLevel.InputEventTrace.Clear",
                    "Type:UnityEngine.AddressableAssets.Addressables");
                Assert.IsTrue(AllowedWith(box, json, nameof(JsonUtility.FromJson), typeof(string), typeof(Type)), boxType.Name);
                Assert.IsFalse(box.CheckTypeAllowed(addressables), boxType.Name);
                Assert.IsFalse(box.CheckMethodAllowed(out _, typeof(Font), ".ctor", new[] { SerializedTypeDescriptorBuilder.FromNativeType(typeof(string)) }, null, "Void .ctor(System.String)"), boxType.Name);
                Assert.IsTrue(box.CheckMethodAllowed(out _, typeof(Font), ".ctor", Array.Empty<SerializedTypeDescriptor>(), null, "Void .ctor()"), boxType.Name);
                Assert.IsFalse(AllowedWith(box, trace, "WriteTo", typeof(string)), boxType.Name);
                Assert.IsTrue(AllowedWith(box, trace, "Clear"), boxType.Name);
                Assert.IsFalse(box.CheckMethodAllowed(out _, fonts, "CreateFontAsset", null, null, "TMPro.TMP_FontAsset CreateFontAsset(System.String, Int32, Int32, Int32, UnityEngine.TextCore.LowLevel.GlyphRenderMode, Int32, Int32)"), boxType.Name);
                Assert.IsTrue(box.CheckMethodAllowed(out _, fonts, "CreateFontAsset", null, null, "TMPro.TMP_FontAsset CreateFontAsset(UnityEngine.Font)"), boxType.Name);
            }
        }

        [Test]
        public void ComponentsContentMayCarry_CanBeAskedFor()
        {
            string[] names =
            {
                "AudioLink.AudioLink", "GatorDragonGames.JigglePhysics.JiggleRig", "BasisObjectSyncNetworking", "BasisSeatSync",
                "Basis.Scripts.Networking.Sync.BasisSyncedObject", "Basis.Scripts.BasisSdk.Contacts.BasisContactReceiver", "BasisMediaPlayerNetworking",
                "Basis.Scripts.Vehicles.Main.BasisVehicleBody", "Basis.Scripts.Vehicles.Parts.BasisVehiclePart", "Basis.Scripts.BasisSdk.BasisHeadChop+HeadChopTarget",
                "BilliardsModule", "SteamAudio.SteamAudioManager", "BasisAvatarPedestal",
            };
            string[] closed = { "Field:BasisAvatarPedestal.LoadableBundle", "Field:BasisLoadInGameobjectAddressable.LoadRequest", "Method:SteamAudio.SteamAudioManager.ExportActiveScene" };
            foreach (Type boxType in ScriptBoxes)
            {
                List<string> items = new List<string>(Array.ConvertAll(names, name => "Type:" + name)) { "Field:AudioLink.AudioLink.gain", "Method:AudioLink.AudioLink.DisableAudioLink", "Type:BasisLoadInGameobjectAddressable" };
                items.AddRange(closed);
                CilboxBasisCommon asking = GrantedBox(boxType), box = GrantedBox(boxType, items.ToArray());
                foreach (string name in names)
                {
                    Assert.IsTrue(box.CheckTypeAllowed(Client(name)), boxType.Name + " " + name);
                }
                Assert.IsFalse(asking.CheckTypeAllowed(Client("AudioLink.AudioLink")), boxType.Name + " still asks");
                Assert.IsTrue(box.CheckFieldAllowed(Client("AudioLink.AudioLink"), "gain"), boxType.Name);
                Assert.IsTrue(Allowed(box, Client("AudioLink.AudioLink"), "DisableAudioLink"), boxType.Name);
                Assert.IsFalse(box.CheckFieldAllowed(Client("BasisAvatarPedestal"), "LoadableBundle"), boxType.Name);
                Assert.IsFalse(box.CheckFieldAllowed(Client("BasisLoadInGameobjectAddressable"), "LoadRequest"), boxType.Name);
                Assert.IsFalse(Allowed(box, Client("SteamAudio.SteamAudioManager"), "ExportActiveScene"), boxType.Name);
            }
        }

        [Serializable]
        public sealed class OwnValues
        {
            public Vector3 place = new Vector3(1, 2, 3);
        }

        [Test]
        public void Json_IsForPlainData_NotForClientObjects()
        {
            BasisLoadableBundle bundle = new BasisLoadableBundle { UnlockPassword = "marker" };
            foreach (Type boxType in ScriptBoxes)
            {
                CilboxBasisCommon box = GrantedBox(boxType, "Type:UnityEngine.JsonUtility", "Method:UnityEngine.JsonUtility.ToJson", "Method:UnityEngine.JsonUtility.FromJsonOverwrite");
                box.usage ??= new CilboxUsage(box);
                MethodInfo write = Json(box, nameof(JsonUtility.ToJson), typeof(object)), pretty = Json(box, nameof(JsonUtility.ToJson), typeof(object), typeof(bool)), read = Json(box, nameof(JsonUtility.FromJsonOverwrite), typeof(string), typeof(object));
                Assert.AreEqual(JsonUtility.ToJson(new Vector3(1, 2, 3)), write.Invoke(null, new object[] { new Vector3(1, 2, 3) }));
                Assert.AreEqual(JsonUtility.ToJson(new Color(1, 0, 0), true), pretty.Invoke(null, new object[] { new Color(1, 0, 0), true }));
                AnimationCurve curve = AnimationCurve.Linear(0, 0, 1, 1);
                Assert.AreEqual(JsonUtility.ToJson(curve), write.Invoke(null, new object[] { curve }));
                Assert.AreEqual("{}", write.Invoke(null, new object[] { bundle }));
                Assert.AreEqual("{}", write.Invoke(null, new object[] { new List<BasisLoadableBundle> { bundle } }));
                Assert.AreEqual("{}", write.Invoke(null, new object[] { new OwnValues() }), "a class of the test assembly counts as one of the client");
                read.Invoke(null, new object[] { "{\"UnlockPassword\":\"other\"}", bundle });
                Assert.AreEqual("marker", bundle.UnlockPassword);
                object place = new Vector3(1, 2, 3);
                read.Invoke(null, new object[] { "{\"x\":5}", place });
                Assert.AreEqual(new Vector3(5, 2, 3), place);
            }
        }

        static int marks;
        public static void Mark(string text) => marks++;

        static string StoredCall => "{\"m_PersistentCalls\":{\"m_Calls\":[{\"m_Target\":{\"instanceID\":0},\"m_TargetAssemblyTypeName\":\"" + typeof(BasisCilboxConsentTests).FullName + ", " + typeof(BasisCilboxConsentTests).Assembly.GetName().Name
            + "\",\"m_MethodName\":\"Mark\",\"m_Mode\":5,\"m_Arguments\":{\"m_StringArgument\":\"marker\"},\"m_CallState\":2}]}}";

        [Serializable]
        public sealed class HoldsAnEvent
        {
            public string text;
            public UnityEngine.Events.UnityEvent call;
        }

        [Test]
        public void Json_DoesNotFillEvents()
        {
            UnityEngine.Events.UnityEvent direct = JsonUtility.FromJson<UnityEngine.Events.UnityEvent>(StoredCall);
            Assert.AreEqual(1, direct.GetPersistentEventCount(), "the text is a stored call");
            foreach (Type boxType in ScriptBoxes)
            {
                CilboxBasisCommon box = GrantedBox(boxType, "Type:UnityEngine.JsonUtility", "Method:UnityEngine.JsonUtility.FromJson", "Method:UnityEngine.JsonUtility.FromJsonOverwrite", "Type:UnityEngine.UI.Button+ButtonClickedEvent", "Type:UnityEngine.EventSystems.EventTrigger+Entry");
                box.usage ??= new CilboxUsage(box);
                MethodInfo over = Json(box, nameof(JsonUtility.FromJsonOverwrite), typeof(string), typeof(object)), read = Json(box, nameof(JsonUtility.FromJson), typeof(string), typeof(Type));
                object[] targets = { new UnityEngine.Events.UnityEvent(), new UnityEngine.Events.UnityEvent<string>(), new UnityEngine.UI.Button.ButtonClickedEvent(), new UnityEngine.EventSystems.EventTrigger.Entry(), new List<UnityEngine.Events.UnityEvent> { new UnityEngine.Events.UnityEvent() } };
                foreach (object target in targets)
                {
                    over.Invoke(null, new object[] { StoredCall, target });
                    over.Invoke(null, new object[] { "{\"callback\":" + StoredCall + "}", target });
                    int calls = target is UnityEngine.Events.UnityEventBase called ? called.GetPersistentEventCount() : target is UnityEngine.EventSystems.EventTrigger.Entry entry ? entry.callback.GetPersistentEventCount() : ((List<UnityEngine.Events.UnityEvent>)target)[0].GetPersistentEventCount();
                    Assert.AreEqual(0, calls, target.GetType().Name);
                    Assert.IsNull(read.Invoke(null, new object[] { StoredCall, target.GetType() }), target.GetType().Name);
                }
                Assert.IsTrue(box.CheckMethodAllowed(out MethodInfo generic, typeof(JsonUtility), "FromJson", new[] { SerializedTypeDescriptorBuilder.FromNativeType(typeof(string)) }, new[] { SerializedTypeDescriptorBuilder.FromNativeType(typeof(UnityEngine.Events.UnityEvent)) }, "FromJson"));
                Assert.IsNull(generic.Invoke(null, new object[] { StoredCall }));
                Assert.IsTrue(box.CheckMethodAllowed(out generic, typeof(JsonUtility), "FromJson", new[] { SerializedTypeDescriptorBuilder.FromNativeType(typeof(string)) }, new[] { SerializedTypeDescriptorBuilder.FromNativeType(typeof(Vector3)) }, "FromJson"));
                Assert.AreEqual(new Vector3(1, 2, 3), generic.Invoke(null, new object[] { "{\"x\":1,\"y\":2,\"z\":3}" }));
                Assert.AreEqual(Color.red, read.Invoke(null, new object[] { JsonUtility.ToJson(Color.red), typeof(Color) }));
                AnimationCurve curve = AnimationCurve.Linear(0, 0, 1, 1);
                Assert.AreEqual(JsonUtility.FromJson<AnimationCurve>(JsonUtility.ToJson(curve)).length, ((AnimationCurve)read.Invoke(null, new object[] { JsonUtility.ToJson(curve), typeof(AnimationCurve) })).length);
            }
        }

        [Test]
        public void StoredScriptFields_BringNoStoredCalls()
        {
            CilboxBasisCommon box = GrantedBox(typeof(CilboxPropBasis));
            CilboxProxy proxy = box.gameObject.AddComponent<CilboxProxy>();
            proxy.box = box;
            string empty = JsonUtility.ToJson(new UnityEngine.Events.UnityEvent());
            proxy.serializedObjectData = Stored(Json(typeof(Vector3), JsonUtility.ToJson(Vector3.one)), Json(typeof(UnityEngine.Events.UnityEvent), empty));
            string before = proxy.serializedObjectData;
            Clean(box.gameObject);
            Assert.AreEqual(before, proxy.serializedObjectData, "fields without calls stay as they are");

            SerializedProxyField list = new SerializedProxyField { fieldType = (byte)ProxyFieldType.Array, fieldName = "list", elementType = SerializedTypeDescriptorBuilder.FromNativeType(typeof(UnityEngine.Events.UnityEvent)), arrayElements = new[] { Json(typeof(UnityEngine.Events.UnityEvent), StoredCall) } };
            SerializedProxyField renamed = Json(typeof(UnityEngine.Events.UnityEvent<string>), StoredCall);
            renamed.elementType.genericName = "UnityEngine.Vector3";
            proxy.serializedObjectData = Stored(Json(typeof(Vector3), JsonUtility.ToJson(Vector3.one)), Json(typeof(UnityEngine.Events.UnityEvent), StoredCall), Json(typeof(HoldsAnEvent), "{\"call\":" + StoredCall + "}"), renamed, list);
            Clean(box.gameObject);
            SerializedProxyField[] fields = SerializedProxy.DeserializeString(proxy.serializedObjectData).fields;
            Assert.AreEqual(JsonUtility.ToJson(Vector3.one), fields[0].data);
            Assert.AreEqual("{}", fields[1].data);
            Assert.AreEqual("{}", fields[2].data);
            Assert.AreEqual("{}", fields[3].data);
            Assert.AreEqual("{}", fields[4].arrayElements[0].data);
        }

        static SerializedTypeDescriptor Described(Type type, Type underlying)
        {
            SerializedTypeDescriptor described = SerializedTypeDescriptorBuilder.FromNativeType(type);
            described.underlyingType = SerializedTypeDescriptorBuilder.FromNativeType(underlying);
            return described;
        }

        static SerializedProxyField Json(SerializedTypeDescriptor type, string data) => new SerializedProxyField { fieldType = (byte)ProxyFieldType.Json, fieldName = "field", elementType = type, data = data };

        CilboxProxy Script(CilboxBasisCommon box, params SerializedProxyField[] fields)
        {
            GameObject host = new GameObject("script");
            host.transform.SetParent(box.transform);
            CilboxProxy proxy = host.AddComponent<CilboxProxy>();
            proxy.box = box;
            proxy.serializedObjectData = Stored(fields);
            return proxy;
        }

        [Test]
        public void StoredScriptFields_AreReadByTheTypeTheInterpreterUses()
        {
            CilboxBasisCommon box = GrantedBox(typeof(CilboxPropBasis));
            Type call = typeof(UnityEngine.Events.UnityEvent);
            SerializedTypeDescriptor argument = SerializedTypeDescriptorBuilder.FromNativeType(typeof(List<Vector3>));
            argument.genericArgs[0] = Described(typeof(Vector3), call);
            SerializedTypeDescriptor twice = Described(typeof(Vector3), typeof(Vector3));
            twice.underlyingType.underlyingType = SerializedTypeDescriptorBuilder.FromNativeType(call);
            SerializedTypeDescriptor qualified = SerializedTypeDescriptorBuilder.FromNativeType(typeof(List<float>));
            qualified.typeName = "UnityEngine.Vector3";
            qualified.genericName = typeof(UnityEngine.Events.UnityEvent<>).AssemblyQualifiedName;
            SerializedProxyField list = new SerializedProxyField { fieldType = (byte)ProxyFieldType.Array, fieldName = "list", elementType = Described(typeof(Vector3), call), arrayElements = new[] { Json(Described(typeof(Vector3), call), StoredCall) } };
            CilboxProxy proxy = Script(box, Json(Described(typeof(Vector3), call), StoredCall), Json(argument, StoredCall), Json(twice, StoredCall), Json(qualified, StoredCall), list, Json(Described(typeof(Vector3), typeof(Color)), JsonUtility.ToJson(Color.red)));
            Clean(box.gameObject);
            SerializedProxyField[] fields = SerializedProxy.DeserializeString(proxy.serializedObjectData).fields;
            for (int i = 0; i < 4; i++)
            {
                Assert.AreEqual("{}", fields[i].data, i.ToString());
            }
            Assert.AreEqual("{}", fields[4].arrayElements[0].data);
            Assert.AreEqual(JsonUtility.ToJson(Color.red), fields[5].data);
        }

        [Test]
        public void StoredScriptFields_ThatCannotBeRead_KeepOnlyTheirScriptOff()
        {
            FieldInfo state = typeof(CilboxBasisCommon).GetField("consentState", BindingFlags.Instance | BindingFlags.NonPublic);
            Type call = typeof(UnityEngine.Events.UnityEvent);
            SerializedTypeDescriptor nameless = SerializedTypeDescriptorBuilder.FromNativeType(typeof(Vector3));
            nameless.typeName = "[]";
            GameObject root = new GameObject("content");
            try
            {
                CilboxBasisCommon[] boxes = { GrantedBox(typeof(CilboxPropBasis)), GrantedBox(typeof(CilboxPropBasis)), GrantedBox(typeof(CilboxPropBasis)) };
                foreach (CilboxBasisCommon box in boxes)
                {
                    box.transform.SetParent(root.transform);
                    state.SetValue(box, Enum.ToObject(state.FieldType, 0));
                }
                object unchecked0 = state.GetValue(boxes[0]);
                CilboxProxy first = Script(boxes[0], Json(nameless, "{}x"), Json(Described(typeof(Vector3), call), StoredCall), Json(typeof(Vector3), JsonUtility.ToJson(Vector3.one)));
                CilboxProxy unreadable = Script(boxes[1]);
                unreadable.serializedObjectData = "not stored fields";
                CilboxProxy last = Script(boxes[2], Json(typeof(Vector3), JsonUtility.ToJson(Vector3.one)), Json(call, StoredCall));
                Assert.DoesNotThrow(() => Clean(root));

                SerializedProxyField[] fields = SerializedProxy.DeserializeString(first.serializedObjectData).fields;
                Assert.AreEqual("{}", fields[0].data);
                Assert.AreEqual("{}", fields[1].data);
                Assert.AreEqual(JsonUtility.ToJson(Vector3.one), fields[2].data);
                Assert.IsTrue(string.IsNullOrEmpty(unreadable.serializedObjectData));
                unreadable.RuntimeProxyLoad();
                Assert.IsNull(unreadable.fields, "the script did not start");
                fields = SerializedProxy.DeserializeString(last.serializedObjectData).fields;
                Assert.AreEqual(JsonUtility.ToJson(Vector3.one), fields[0].data);
                Assert.AreEqual("{}", fields[1].data);
                foreach (CilboxBasisCommon box in boxes)
                {
                    Assert.AreNotEqual(unchecked0, state.GetValue(box), "every script was looked at");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        static void Clean(GameObject root) => typeof(CilboxBasisCommon).Assembly.GetType("Cilbox.CilboxBasisConsent", true).GetMethod("GateContent", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public).Invoke(null, new object[] { root });

        static SerializedProxyField Json(Type type, string data) => new SerializedProxyField { fieldType = (byte)ProxyFieldType.Json, fieldName = "field", elementType = SerializedTypeDescriptorBuilder.FromNativeType(type), data = data };

        static string Stored(params SerializedProxyField[] fields) => new SerializedProxy { fields = fields }.SerializeString();

        static MethodInfo Json(CilboxBasisCommon box, string name, params Type[] parameters)
        {
            Assert.IsTrue(box.CheckMethodAllowed(out MethodInfo method, typeof(JsonUtility), name, Array.ConvertAll(parameters, SerializedTypeDescriptorBuilder.FromNativeType), Array.Empty<SerializedTypeDescriptor>(), name), name);
            Assert.IsNotNull(method, name);
            return method;
        }

        [Test]
        public void ClientClasses_AreMarkedAsDangerous_ScriptShimsAreNot()
        {
            Assert.IsTrue(BasisCilboxPermissionText.AnySevere(new[] { "Method:Basis.Scripts.BasisSdk.Players.BasisLocalPlayer.Teleport" }));
            Assert.IsTrue(BasisCilboxPermissionText.AnySevere(new[] { "Type:BasisHandHeldCamera" }));
            Assert.IsFalse(BasisCilboxPermissionText.AnySevere(new[] { "Type:Basis.Shims.BasisMenuShim" }));
        }

        [Test]
        public void InMemoryStreams_AreNotPartOfTheFloor()
        {
            CilboxPropBasis prop = AddBox<CilboxPropBasis>();
            Assert.IsTrue(prop.CheckTypeAllowed("System.IO.MemoryStream"));
            Assert.IsTrue(prop.CheckTypeAllowed("System.IO.BinaryReader"));
            Assert.IsTrue(prop.CheckTypeAllowed("System.Diagnostics.Stopwatch"));
            MethodInfo floored = typeof(CilboxBasisCommon).GetMethod("Floored", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(floored, "CilboxBasisCommon.Floored moved.");
            Assert.IsFalse((bool)floored.Invoke(null, new object[] { "System.IO.MemoryStream" }));
            Assert.IsTrue((bool)floored.Invoke(null, new object[] { "System.IO.FileStream" }));
        }

        [Test]
        public void APropCannotOpenLocalMedia_EvenWithConsent()
        {
            Type player = Type.GetType("BasisMediaPlayer, BasisMediaPlayer", true);
            CilboxPropBasis prop = AddBox<CilboxPropBasis>();
            Grant(prop, "Method:BasisMediaPlayer.LoadLocalPath", "Method:BasisMediaPlayer.LoadSource", "Method:BasisMediaPlayer.CaptureScreenshot");
            Assert.IsFalse(prop.CheckMethodAllowed(out _, player, "LoadLocalPath", null, null, "LoadLocalPath"));
            Assert.IsFalse(prop.CheckMethodAllowed(out _, player, "LoadSource", null, null, "LoadSource"));
            Assert.IsFalse(prop.CheckMethodAllowed(out _, player, "CaptureScreenshot", null, null, "CaptureScreenshot"));
        }

        [Test]
        public void APropReachesOnlyTheMediaPlayersPublicMethods_EvenWithConsent()
        {
            Type player = Type.GetType("BasisMediaPlayer, BasisMediaPlayer", true);
            CilboxPropBasis prop = AddBox<CilboxPropBasis>();
            Grant(prop,
                "Method:BasisMediaPlayer.LoadUrl",
                "Method:BasisMediaPlayer.OpenPreparedUrl",
                "Method:BasisMediaPlayer.OpenStreams",
                "Method:BasisMediaPlayer.WhenApproved",
                "Method:BasisMediaPlayer.EndSession");

            Assert.IsTrue(AllowedWith(prop, player, "Play"));
            Assert.IsTrue(AllowedWith(prop, player, "LoadUrl", typeof(string)));
            Assert.IsTrue(AllowedWith(prop, player, "Open", typeof(string), typeof(string)));
            Assert.IsTrue(AllowedWith(prop, player, "get_State"));
            Assert.IsFalse(AllowedWith(prop, player, "LoadUrl", typeof(string), typeof(bool)));
            Assert.IsFalse(AllowedWith(prop, player, "OpenPreparedUrl", typeof(string)));
            Assert.IsFalse(AllowedWith(prop, player, "OpenStreams", typeof(string), typeof(string), typeof(bool), typeof(bool)));
            Assert.IsFalse(AllowedWith(prop, player, "WhenApproved", typeof(string), typeof(Action<string>), typeof(Action<bool>), typeof(bool)));
            Assert.IsFalse(AllowedWith(prop, player, "EndSession"));
            Assert.IsFalse(AllowedWith(prop, player, "set_LoadPending", typeof(bool)));
            Assert.IsTrue(prop.CheckMethodAllowed(out _, player, "LoadUrl", null, null, "Void LoadUrl(System.String)"));
            Assert.IsFalse(prop.CheckMethodAllowed(out _, player, "LoadUrl", null, null, "Void LoadUrl(System.String, Boolean)"));
            Assert.IsFalse(prop.CheckMethodAllowed(out _, player, "OpenPreparedUrl", null, null, "Void OpenPreparedUrl(System.String)"));

            object scan = BeginScan(prop);
            try
            {
                Assert.IsTrue(AllowedWith(prop, player, "OpenPreparedUrl", typeof(string)));
            }
            finally
            {
                Field("consentScan").SetValue(prop, null);
            }

            CollectionAssert.AreEquivalent(new[] { "Method:BasisMediaPlayer.OpenPreparedUrl" }, Set(scan, "Blocked"));
        }

        [Test]
        public void TheDescription_GroupsByWhatItDoes_DangerousFirst()
        {
            List<BasisCilboxPermissionText.Line> lines = BasisCilboxPermissionText.Describe(new[]
            {
                "Method:UnityEngine.GameObject.AddComponent",
                "Type:System.IO.File",
                "Method:System.IO.File.ReadAllText",
                "Type:" + WebRequest,
                "Type:Some.Unknown.Thing",
                "Method:UnityEngine.WWWForm..ctor",
            });

            Assert.AreEqual(4, lines.Count);
            Assert.IsTrue(lines[0].Severe);
            Assert.AreEqual("File, File.ReadAllText", lines[0].Detail);
            Assert.IsTrue(lines[1].Severe);
            Assert.AreEqual("UnityWebRequest", lines[1].Detail);
            Assert.IsFalse(lines[2].Severe);
            Assert.AreEqual("GameObject.AddComponent", lines[2].Detail);
            Assert.IsFalse(lines[3].Severe);
            Assert.AreEqual("Thing, WWWForm..ctor", lines[3].Detail);
            Assert.IsTrue(BasisCilboxPermissionText.AnySevere(new[] { "Method:UnityEngine.Application.OpenURL" }));
            Assert.IsFalse(BasisCilboxPermissionText.AnySevere(new[] { "Method:UnityEngine.GameObject.AddComponent" }));
            Assert.IsTrue(BasisCilboxPermissionText.AnySevere(new[] { "Method:UnityEngine.PlayerPrefs.GetString" }));
        }

        [Test]
        public void ThePrompt_ShowsTheCallsInTheCode_WhenItKnowsThem()
        {
            List<BasisCilboxPermissionText.Use> uses = new List<BasisCilboxPermissionText.Use>
            {
                new BasisCilboxPermissionText.Use("Type:System.IO.File", "Leaderboard.Upload", "File.ReadAllText()"),
                new BasisCilboxPermissionText.Use("Type:System.IO.File", "Leaderboard.Refresh", "File.ReadAllText()"),
                new BasisCilboxPermissionText.Use("Type:System.IO.File", "Leaderboard.Upload", "File.WriteAllText()"),
            };
            List<BasisCilboxPermissionText.Line> lines = BasisCilboxPermissionText.Describe(new[] { "Type:System.IO.File", "Type:System.IO.Path", "Method:UnityEngine.GameObject.AddComponent" }, uses);

            Assert.AreEqual(2, lines.Count);
            Assert.AreEqual("File.ReadAllText(), File.WriteAllText(), Path", lines[0].Detail);
            Assert.AreEqual("GameObject.AddComponent", lines[1].Detail);
        }

        [Test]
        public void ThePrompt_AndMoreInfo_ListEveryPermission_NeverAMoreCount()
        {
            List<string> items = new List<string>();
            List<string> names = new List<string>();
            List<BasisCilboxPermissionText.Use> uses = new List<BasisCilboxPermissionText.Use>();
            for (int i = 0; i < 20; i++)
            {
                items.Add($"Method:System.IO.File.Call{i}");
                names.Add($"File.Call{i}");
            }
            for (int i = 0; i < 20; i++)
            {
                uses.Add(new BasisCilboxPermissionText.Use(items[i], $"Script{i:00}.Run", $"File.Call{i}()"));
                uses.Add(new BasisCilboxPermissionText.Use(items[i], "Script00.Run", $"File.Call{i}()"));
            }
            items.Add("Type:System.IO.Path");

            List<BasisCilboxPermissionText.Line> lines = BasisCilboxPermissionText.Describe(items);
            Assert.AreEqual(1, lines.Count);
            Assert.AreEqual(string.Join(", ", names) + ", Path", lines[0].Detail);

            string review = BasisCilboxPermissionText.Review(items, null, uses)[0].Detail;
            for (int i = 1; i < 20; i++) StringAssert.Contains(BasisLocalization.Get("settings.cilboxPermissions.review.in", $"Script{i:00}.Run", $"File.Call{i}()"), review);
            List<string> calls = names.ConvertAll(name => name + "()");
            StringAssert.Contains(BasisLocalization.Get("settings.cilboxPermissions.review.in", "Script00.Run", string.Join(", ", calls)), review);
            StringAssert.Contains(BasisLocalization.Get("settings.cilboxPermissions.review.unplaced", "Path"), review);
        }

        [Test]
        public void ThePrompt_SaysWhoseAvatarItIs_OrWhoSpawnedIt()
        {
            Assert.AreEqual(BasisLocalization.Get("settings.cilboxPermissions.prompt.bodyOwner", "Fox", BasisCilboxConsentPrompt.KindLabel("Avatar"), "Bob"), BasisCilboxConsentPrompt.Body("Fox", "Avatar", "Bob", false));
            Assert.AreEqual(BasisLocalization.Get("settings.cilboxPermissions.prompt.bodyYours", "Fox", BasisCilboxConsentPrompt.KindLabel("Avatar")), BasisCilboxConsentPrompt.Body("Fox", "Avatar", null, true));
            Assert.AreEqual(BasisLocalization.Get("settings.cilboxPermissions.prompt.bodySpawned", "Gun", BasisCilboxConsentPrompt.KindLabel("Prop"), "Bob"), BasisCilboxConsentPrompt.Body("Gun", "Prop", "Bob", false));
            Assert.AreEqual(BasisLocalization.Get("settings.cilboxPermissions.prompt.bodySpawnedYours", "Gun", BasisCilboxConsentPrompt.KindLabel("Prop")), BasisCilboxConsentPrompt.Body("Gun", "Prop", null, true));
            Assert.AreEqual(BasisLocalization.Get("settings.cilboxPermissions.prompt.body", "Gun", BasisCilboxConsentPrompt.KindLabel("Prop")), BasisCilboxConsentPrompt.Body("Gun", "Prop", " ", false));
            Assert.AreEqual(BasisLocalization.Get("settings.cilboxPermissions.prompt.body", "Silk", BasisCilboxConsentPrompt.KindLabel("World")), BasisCilboxConsentPrompt.Body("Silk", "World", "Bob", true));
        }

        static List<BasisCilboxPermissionText.Use> UsesOf(CilboxBasisCommon box, params string[] items)
        {
            object scan = Activator.CreateInstance(Field("consentScan").FieldType, true);
            Set(scan, "Items").UnionWith(items);
            MethodInfo uses = typeof(CilboxBasisCommon).Assembly.GetType("Cilbox.CilboxBasisConsent", true).GetMethod("Uses", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(uses, "CilboxBasisConsent.Uses moved; this test cannot check where scripts use their permissions.");
            return (List<BasisCilboxPermissionText.Use>)uses.Invoke(null, new[] { box, scan });
        }

        [Test]
        public void MoreInfo_NamesTheScriptMethodBehindEachRequest()
        {
            CilboxPropBasis prop = AddBox<CilboxPropBasis>();
            prop.metadatas = new[]
            {
                null,
                new CilMetadataTokenInfo(MetaTokenType.mtMethod) { nativeMethod = typeof(System.IO.File).GetMethod(nameof(System.IO.File.ReadAllText), new[] { typeof(string) }) },
                new CilMetadataTokenInfo(MetaTokenType.mtType) { nativeType = typeof(System.IO.DirectoryInfo) },
            };
            prop.classesList = new[]
            {
                new CilboxClass
                {
                    className = "Silk.Leaderboard",
                    methods = new[]
                    {
                        new CilboxMethod { methodName = "Upload", byteCode = new byte[] { 0x45, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x28, 1, 0, 0, 0, 0x74, 2, 0, 0, 0, 0x2A } },
                        new CilboxMethod { methodName = "Start", typeLocals = new[] { typeof(System.IO.FileInfo) }, byteCode = new byte[] { 0x2A } },
                    },
                },
                new CilboxClass
                {
                    className = "Silk.Leaderboard+<>c",
                    methods = new[] { new CilboxMethod { methodName = "<Refresh>b__4_0", byteCode = new byte[] { 0x28, 1, 0, 0, 0, 0x2A } } },
                },
            };

            List<BasisCilboxPermissionText.Use> uses = UsesOf(prop, "Type:System.IO.File", "Type:System.IO.DirectoryInfo", "Type:System.IO.FileInfo", "Type:System.IO.Path");

            CollectionAssert.AreEquivalent(new[]
            {
                "Type:System.IO.File|Leaderboard.Upload|File.ReadAllText()",
                "Type:System.IO.DirectoryInfo|Leaderboard.Upload|DirectoryInfo",
                "Type:System.IO.FileInfo|Leaderboard.Start|FileInfo",
                "Type:System.IO.File|Leaderboard.Refresh|File.ReadAllText()",
            }, uses.ConvertAll(use => $"{use.Item}|{use.Where}|{use.Code}"));
        }

        [Test]
        public void MoreInfo_ExplainsEachPermission_ThenWhereTheScriptsUseIt()
        {
            List<BasisCilboxPermissionText.Use> uses = new List<BasisCilboxPermissionText.Use>
            {
                new BasisCilboxPermissionText.Use("Type:System.IO.File", "Leaderboard.Upload", "File.ReadAllText()"),
                new BasisCilboxPermissionText.Use("Type:System.IO.File", "Leaderboard.Upload", "File.WriteAllText()"),
                new BasisCilboxPermissionText.Use("Type:System.IO.File", "Leaderboard.Refresh", "File.ReadAllText()"),
                new BasisCilboxPermissionText.Use("Method:UnityEngine.GameObject.AddComponent", "Spawner‮.Start\n", "GameObject.AddComponent()"),
                new BasisCilboxPermissionText.Use("Type:System.IntPtr", "Leaderboard.Upload", "IntPtr"),
            };
            List<BasisCilboxPermissionText.Line> lines = BasisCilboxPermissionText.Review(
                new[] { "Type:System.IO.File", "Type:System.IO.Path", "Method:UnityEngine.GameObject.AddComponent" },
                new[] { "Type:System.IntPtr" },
                uses);

            Assert.AreEqual(3, lines.Count);
            Assert.IsTrue(lines[0].Severe);
            Assert.AreEqual(BasisLocalization.Get("settings.cilboxPermissions.cap.files"), lines[0].Text);
            CollectionAssert.AreEqual(new[]
            {
                BasisLocalization.Get("settings.cilboxPermissions.why.files"),
                BasisLocalization.Get("settings.cilboxPermissions.review.in", "Leaderboard.Refresh", "File.ReadAllText()"),
                BasisLocalization.Get("settings.cilboxPermissions.review.in", "Leaderboard.Upload", "File.ReadAllText(), File.WriteAllText()"),
                BasisLocalization.Get("settings.cilboxPermissions.review.unplaced", "Path"),
            }, lines[0].Detail.Split('\n'));
            Assert.IsFalse(lines[1].Severe);
            CollectionAssert.AreEqual(new[]
            {
                BasisLocalization.Get("settings.cilboxPermissions.why.addComponents"),
                BasisLocalization.Get("settings.cilboxPermissions.review.in", "Spawner.Start", "GameObject.AddComponent()"),
            }, lines[1].Detail.Split('\n'));
            Assert.IsTrue(lines[2].Severe);
            Assert.AreEqual(BasisLocalization.Get("settings.cilboxPermissions.review.blocked"), lines[2].Text);
            StringAssert.EndsWith(BasisLocalization.Get("settings.cilboxPermissions.review.in", "Leaderboard.Upload", "IntPtr"), lines[2].Detail);
        }

        [Test]
        public void SessionApprovals_CoverOnlyTheirItems_AndRemovingOneRevokesIt()
        {
            string hash = "test-" + Guid.NewGuid().ToString("N");
            string revoked = null;
            Action<string> onRevoked = h => revoked = h;
            BasisCilboxPermissions.OnRevoked += onRevoked;
            try
            {
                BasisCilboxPermissions.Allow(hash, "Test Prop", "Prop", new[] { "Type:" + WebRequest }, false);
                Assert.IsTrue(BasisCilboxPermissions.Covers(hash, new[] { "Type:" + WebRequest }));
                Assert.IsFalse(BasisCilboxPermissions.Covers(hash, new[] { "Type:" + WebRequest, "Type:System.IO.File" }));
                Assert.IsFalse(BasisCilboxPermissions.Find(hash).Remembered);
                Assert.IsTrue(BasisCilboxPermissions.GetAll().Exists(a => a.ContentHash == hash));

                BasisCilboxPermissions.Remove(hash);
                Assert.AreEqual(hash, revoked);
                Assert.IsNull(BasisCilboxPermissions.Find(hash));
            }
            finally
            {
                BasisCilboxPermissions.OnRevoked -= onRevoked;
                BasisCilboxPermissions.Remove(hash);
            }
        }

        [Test]
        public void ADecline_LastsForTheSession_UntilTheContentIsAllowed()
        {
            string hash = "test-" + Guid.NewGuid().ToString("N");
            try
            {
                Assert.IsFalse(BasisCilboxPermissions.IsDeclined(hash));
                BasisCilboxPermissions.Decline(hash);
                Assert.IsTrue(BasisCilboxPermissions.IsDeclined(hash));
                BasisCilboxPermissions.Allow(hash, "Test Prop", "Prop", new[] { "Type:" + WebRequest }, false);
                Assert.IsFalse(BasisCilboxPermissions.IsDeclined(hash));
            }
            finally
            {
                BasisCilboxPermissions.Remove(hash);
            }
        }
    }
}
