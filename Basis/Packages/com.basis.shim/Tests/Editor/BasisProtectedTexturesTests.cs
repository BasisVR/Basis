using Unity.Scripting.LifecycleManagement;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Basis.Scripts.Common;
using Cilbox;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Basis.Tests.Sync
{
    [NoAutoStaticsCleanup]
    public sealed class BasisProtectedTexturesTests
    {
        static readonly Type[] BoxTypes = { typeof(CilboxSceneBasis), typeof(CilboxPropBasis), typeof(CilboxAvatarBasis) };
        readonly List<GameObject> hosts = new List<GameObject>();
        readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();
        [TearDown]
        public void TearDown()
        {
            foreach (UnityEngine.Object item in owned)
            {
                if (item is Texture texture)
                {
                    BasisProtectedTextures.Release(texture);
                }
                if (item is RenderTexture rt && RenderTexture.active == rt)
                {
                    RenderTexture.active = null;
                }
                if (item != null)
                {
                    UnityEngine.Object.DestroyImmediate(item);
                }
            }
            owned.Clear();
            foreach (GameObject host in hosts)
            {
                if (host != null)
                {
                    UnityEngine.Object.DestroyImmediate(host);
                }
            }
            hosts.Clear();
        }
        T Own<T>(T item) where T : UnityEngine.Object
        {
            owned.Add(item);
            return item;
        }
        RenderTexture Target(int size = 8)
        {
            RenderTexture texture = Own(new RenderTexture(size, size, 0, RenderTextureFormat.ARGB32));
            texture.Create();
            return texture;
        }
        static void Fill(RenderTexture texture, Color colour)
        {
            RenderTexture active = RenderTexture.active;
            RenderTexture.active = texture;
            GL.Clear(true, true, colour);
            RenderTexture.active = active;
        }
        CilboxBasisCommon Box(Type boxType)
        {
            GameObject host = new GameObject(boxType.Name + " protected texture test");
            hosts.Add(host);
            CilboxBasisCommon box = (CilboxBasisCommon)host.AddComponent(boxType);
            box.classes = new Dictionary<string, int>();
            return box;
        }
        static SerializedTypeDescriptor[] Descriptors(IEnumerable<Type> types) => types.Select(SerializedTypeDescriptorBuilder.FromNativeType).ToArray();
        static MethodInfo Redirect(CilboxBasisCommon box, Type declaringType, string name, params Type[] parameters)
        {
            Assert.IsTrue(box.CheckMethodAllowed(out MethodInfo method, declaringType, name, Descriptors(parameters), Array.Empty<SerializedTypeDescriptor>(), name), $"{box.GetType().Name} refuses {declaringType.Name}.{name}.");
            Assert.IsNotNull(method, $"{declaringType.Name}.{name} is not routed through the protected texture filter.");
            Assert.AreEqual("CilboxProtectedTextures", method.DeclaringType.Name);
            return method;
        }
        [Test]
        public void CameraScreenShareAndWebcamTypes_AreRefusedInEveryBox()
        {
            string[] denied = { "BasisScreenShare", "BasisScreenShareClient", "BasisScreenShareWorldScreens", "Basis.Network.Core.BasisScreenShareProtocol", "BasisHandHeldCamera", "BasisCameraFrameRecorder", "Basis.BasisUI.HandHeldCamera.BasisHandHeldCameraUI", "Basis.MediaPipe.BasisMediaPipeCamera", "Basis.Scripts.Common.BasisWebCamShare", "Basis.Scripts.Common.BasisProtectedTextures", "Cilbox.CilboxProtectedTextures", "UnityEngine.WebCamTexture", "UnityEngine.WebCamDevice" };
            foreach (Type boxType in BoxTypes)
            {
                CilboxBasisCommon box = Box(boxType);
                foreach (string type in denied)
                {
                    Assert.IsFalse(box.CheckTypeAllowed(type), $"{boxType.Name} lets a script name {type}.");
                }
                Assert.IsTrue(box.CheckTypeAllowed("UnityEngine.Texture2D"), boxType.Name);
                Assert.IsTrue(box.CheckTypeAllowed("UnityEngine.RenderTexture"), boxType.Name);
            }
        }
        [Test]
        public void FindingTextures_IsRefused_ButFindingComponentsIsNot()
        {
            foreach (Type boxType in BoxTypes)
            {
                CilboxBasisCommon box = Box(boxType);
                SerializedTypeDescriptor[] sort = Descriptors(new[] { typeof(FindObjectsInactive) });
                foreach (Type find in new[] { typeof(Texture), typeof(RenderTexture), typeof(Texture2D), typeof(UnityEngine.Object) })
                {
                    Assert.IsFalse(box.CheckMethodAllowed(out _, typeof(UnityEngine.Object), "FindObjectsByType", sort, Descriptors(new[] { find }), "FindObjectsByType"), $"{boxType.Name} lets a script find every {find.Name}.");
                }
                Assert.IsFalse(box.CheckMethodAllowed(out _, typeof(UnityEngine.Object), "FindObjectsByType", Descriptors(new[] { typeof(Type), typeof(FindObjectsInactive) }), Array.Empty<SerializedTypeDescriptor>(), "FindObjectsByType"), boxType.Name);
            }
            Assert.IsTrue(Box(typeof(CilboxSceneBasis)).CheckMethodAllowed(out _, typeof(UnityEngine.Object), "FindObjectsByType", Descriptors(new[] { typeof(FindObjectsInactive) }), Descriptors(new[] { typeof(Camera) }), "FindObjectsByType"), "finding cameras stopped working");
        }
        [Test]
        public void TextureGetters_HideProtectedTextures()
        {
            RenderTexture texture = Target();
            Material material = Own(new Material(Shader.Find("Unlit/Texture")));
            material.mainTexture = texture;
            foreach (Type boxType in BoxTypes)
            {
                CilboxBasisCommon box = Box(boxType);
                MethodInfo mainTexture = Redirect(box, typeof(Material), "get_mainTexture");
                MethodInfo getTexture = Redirect(box, typeof(Material), "GetTexture", typeof(string));
                Assert.AreSame(texture, mainTexture.Invoke(null, new object[] { material }), boxType.Name);
                BasisProtectedTextures.Protect(texture);
                Assert.IsNull(mainTexture.Invoke(null, new object[] { material }), boxType.Name);
                Assert.IsNull(getTexture.Invoke(null, new object[] { material, "_MainTex" }), boxType.Name);
                BasisProtectedTextures.Release(texture);
            }
        }
        [Test]
        public void GlobalRenderTextures_AreNeverHandedToScripts()
        {
            RenderTexture texture = Target();
            Shader.SetGlobalTexture("_BasisProtectedTextureTest", texture);
            MethodInfo global = Redirect(Box(typeof(CilboxSceneBasis)), typeof(Shader), "GetGlobalTexture", typeof(string));
            Assert.IsNull(global.Invoke(null, new object[] { "_BasisProtectedTextureTest" }));
            Shader.SetGlobalTexture("_BasisProtectedTextureTest", Texture2D.blackTexture);
        }
        [Test]
        public void SharedLightingGlobals_ReachScriptsUnlessProtected()
        {
            RenderTexture texture = Target();
            MethodInfo global = Redirect(Box(typeof(CilboxSceneBasis)), typeof(Shader), "GetGlobalTexture", typeof(string));
            MethodInfo globalId = Redirect(Box(typeof(CilboxSceneBasis)), typeof(Shader), "GetGlobalTexture", typeof(int));
            foreach (string name in new[] { "_APVResL0_L1Rx", "_Udon_LTCGI_Texture_LOD0" })
            {
                Shader.SetGlobalTexture(name, texture);
                Assert.AreSame(texture, global.Invoke(null, new object[] { name }), name);
                Assert.AreSame(texture, globalId.Invoke(null, new object[] { Shader.PropertyToID(name) }), name);
                BasisProtectedTextures.Protect(texture);
                Assert.IsNull(global.Invoke(null, new object[] { name }), name);
                Assert.IsNull(globalId.Invoke(null, new object[] { Shader.PropertyToID(name) }), name);
                BasisProtectedTextures.Release(texture);
                Shader.SetGlobalTexture(name, Texture2D.blackTexture);
            }
        }
        [Test]
        public void ActiveRenderTexture_IsHiddenWhileProtected()
        {
            RenderTexture texture = Target();
            MethodInfo active = Redirect(Box(typeof(CilboxSceneBasis)), typeof(RenderTexture), "get_active");
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = texture;
            try
            {
                Assert.AreSame(texture, active.Invoke(null, null));
                BasisProtectedTextures.Protect(texture);
                Assert.IsNull(active.Invoke(null, null));
            }
            finally
            {
                RenderTexture.active = previous;
            }
        }
        [Test]
        public void ReadPixels_SkipsTheScreenAndProtectedTextures()
        {
            RenderTexture texture = Target();
            Fill(texture, Color.red);
            Texture2D read = Own(new Texture2D(8, 8, TextureFormat.RGBA32, false));
            read.SetPixels32(Enumerable.Repeat(new Color32(0, 0, 255, 255), 64).ToArray());
            read.Apply();
            MethodInfo readPixels = Redirect(Box(typeof(CilboxSceneBasis)), typeof(Texture2D), "ReadPixels", typeof(Rect), typeof(int), typeof(int));
            RenderTexture previous = RenderTexture.active;
            try
            {
                RenderTexture.active = null;
                readPixels.Invoke(null, new object[] { read, new Rect(0, 0, 8, 8), 0, 0 });
                Assert.AreEqual(Color.blue, read.GetPixel(4, 4), "reading the screen was not skipped");
                BasisProtectedTextures.Protect(texture);
                RenderTexture.active = texture;
                readPixels.Invoke(null, new object[] { read, new Rect(0, 0, 8, 8), 0, 0 });
                Assert.AreEqual(Color.blue, read.GetPixel(4, 4), "a protected render texture was read");
                BasisProtectedTextures.Release(texture);
                readPixels.Invoke(null, new object[] { read, new Rect(0, 0, 8, 8), 0, 0 });
                Assert.AreEqual(Color.red, read.GetPixel(4, 4), "an ordinary render texture can no longer be read");
            }
            finally
            {
                RenderTexture.active = previous;
            }
        }
        [Test]
        public void Blit_CarriesProtectionToItsDestination()
        {
            RenderTexture source = Target(), destination = Target(), clean = Target();
            MethodInfo blit = Redirect(Box(typeof(CilboxSceneBasis)), typeof(Graphics), "Blit", typeof(Texture), typeof(RenderTexture));
            blit.Invoke(null, new object[] { source, clean });
            Assert.IsFalse(BasisProtectedTextures.IsProtected(clean));
            BasisProtectedTextures.Protect(source);
            blit.Invoke(null, new object[] { source, destination });
            Assert.IsTrue(BasisProtectedTextures.IsProtected(destination));
        }
        [Test]
        public void MaterialBlit_CarriesProtectionOfTheMaterialsOwnTextures()
        {
            RenderTexture plain = Target(), held = Target(), destination = Target();
            Material material = Own(new Material(Shader.Find("Unlit/Transparent Cutout")));
            material.mainTexture = held;
            MethodInfo blit = Redirect(Box(typeof(CilboxSceneBasis)), typeof(Graphics), "Blit", typeof(Texture), typeof(RenderTexture), typeof(Material), typeof(int));
            blit.Invoke(null, new object[] { plain, destination, material, 0 });
            Assert.IsFalse(BasisProtectedTextures.IsProtected(destination));
            material.mainTexture = held;
            BasisProtectedTextures.Protect(held);
            Assert.IsFalse(BasisProtectedTextures.Showing);
            blit.Invoke(null, new object[] { plain, destination, material, 0 });
            Assert.IsTrue(BasisProtectedTextures.IsProtected(destination));
        }
        [Test]
        public void AsyncReadback_OfAProtectedTexture_ReturnsBlankPixels()
        {
            if (!SystemInfo.supportsAsyncGPUReadback)
            {
                Assert.Ignore("This graphics device has no async readback.");
            }
            RenderTexture texture = Target();
            Fill(texture, Color.red);
            MethodInfo request = Redirect(Box(typeof(CilboxSceneBasis)), typeof(AsyncGPUReadback), "Request", typeof(Texture), typeof(int), typeof(Action<AsyncGPUReadbackRequest>));
            byte[] got = null;
            Action<AsyncGPUReadbackRequest> done = r => got = r.hasError ? null : r.GetData<byte>().ToArray();
            request.Invoke(null, new object[] { texture, 0, done });
            AsyncGPUReadback.WaitAllRequests();
            Assert.IsNotNull(got);
            Assert.AreEqual(255, got[0], "an ordinary texture does not read back");
            BasisProtectedTextures.Protect(texture);
            got = null;
            request.Invoke(null, new object[] { texture, 0, done });
            AsyncGPUReadback.WaitAllRequests();
            Assert.IsNotNull(got);
            Assert.IsTrue(got.All(b => b == 0), "a protected texture read back its pixels");
        }
        [Test]
        public void ComputeShader_WithAProtectedTextureBound_IsNotDispatched()
        {
            ComputeShader shader = AssetDatabase.LoadAssetAtPath<ComputeShader>("Packages/com.basis.imagepickup/Resources/BasisImageDepthVisibility.compute");
            if (shader == null)
            {
                Assert.Ignore("The test compute shader is not installed.");
            }
            RenderTexture texture = Target();
            MethodInfo setTexture = Redirect(Box(typeof(CilboxSceneBasis)), typeof(ComputeShader), "SetTexture", typeof(int), typeof(string), typeof(Texture));
            MethodInfo mayDispatch = setTexture.DeclaringType.GetMethod("MayDispatch", BindingFlags.Static | BindingFlags.NonPublic);
            setTexture.Invoke(null, new object[] { shader, 0, "_BasisProtectedTextureTest", texture });
            Assert.IsTrue((bool)mayDispatch.Invoke(null, new object[] { shader }));
            BasisProtectedTextures.Protect(texture);
            Assert.IsFalse((bool)mayDispatch.Invoke(null, new object[] { shader }));
            setTexture.Invoke(null, new object[] { shader, 0, "_BasisProtectedTextureTest", Texture2D.blackTexture });
            Assert.IsTrue((bool)mayDispatch.Invoke(null, new object[] { shader }));
        }
        [Test]
        public void SetTextureFromGlobal_AndNativePointers_AreRefused()
        {
            foreach (Type boxType in BoxTypes)
            {
                CilboxBasisCommon box = Box(boxType);
                Assert.IsFalse(box.CheckMethodAllowed(out _, typeof(ComputeShader), nameof(ComputeShader.SetTextureFromGlobal), Descriptors(new[] { typeof(int), typeof(string), typeof(string) }), Array.Empty<SerializedTypeDescriptor>(), "SetTextureFromGlobal"), boxType.Name);
            }
        }
        [Test]
        public void Follow_ProtectsWhileTheSourceIsProtected_AndClearsAfter()
        {
            RenderTexture source = Target(), plain = Target(), destination = Target();
            BasisProtectedTextures.ProtectLive(source);
            Assert.IsTrue(BasisProtectedTextures.Showing);
            BasisProtectedTextures.Follow(source, destination);
            Assert.IsTrue(BasisProtectedTextures.IsProtected(destination));
            BasisProtectedTextures.Follow(plain, destination);
            Assert.IsFalse(BasisProtectedTextures.IsProtected(destination));
            BasisProtectedTextures.Follow(source, destination);
            BasisProtectedTextures.Unfollow(destination);
            Assert.IsFalse(BasisProtectedTextures.IsProtected(destination));
            BasisProtectedTextures.Release(source);
            Assert.IsFalse(BasisProtectedTextures.Showing);
        }
        [Test]
        public void DestroyedLiveTextures_StopShowing()
        {
            RenderTexture source = new RenderTexture(4, 4, 0);
            BasisProtectedTextures.ProtectLive(source);
            Assert.IsTrue(BasisProtectedTextures.Showing);
            UnityEngine.Object.DestroyImmediate(source);
            Assert.IsFalse(BasisProtectedTextures.Showing);
        }
    }
}
