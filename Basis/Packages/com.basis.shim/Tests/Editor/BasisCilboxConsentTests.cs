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

        [SetUp]
        public void SetUp()
        {
            untrustedBefore = BasisSettingsDefaults.AllowUntrustedScriptPermissions.RawValue;
            BasisSettingsDefaults.AllowUntrustedScriptPermissions.RawValue = true;
        }

        [TearDown]
        public void TearDown()
        {
            BasisSettingsDefaults.AllowUntrustedScriptPermissions.RawValue = untrustedBefore;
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

        static FieldInfo Field(string name)
        {
            FieldInfo field = typeof(CilboxBasisCommon).GetField(name, Internal);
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
                "Method:Unity.Collections.NativeArray.get_Item");

            Assert.IsFalse(scene.CheckTypeAllowed("System.IntPtr"));
            Assert.IsFalse(scene.CheckTypeAllowed("System.Runtime.InteropServices.Marshal"));
            Assert.IsFalse(scene.CheckTypeAllowed("System.Runtime.CompilerServices.Unsafe"));
            Assert.IsFalse(scene.CheckTypeAllowed(typeof(byte).MakePointerType()));
            Assert.IsFalse(Allowed(scene, typeof(GameObject), nameof(GameObject.SetActive), "Void SetActive(Byte*)"));
            Assert.IsFalse(Allowed(scene, typeof(Unity.Collections.NativeArray<byte>), "get_Item"));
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
