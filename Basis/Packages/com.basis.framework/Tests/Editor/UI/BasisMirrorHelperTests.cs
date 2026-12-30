using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Basis.Tests.UI
{
    public class BasisMirrorHelperTests
    {
        [Test]
        public void Mirror_GetsBackTheWatcherAWorldScanRemoved()
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            try
            {
                BasisSDKMirror mirror = go.AddComponent<BasisSDKMirror>();
                mirror.Renderer = go.GetComponent<MeshRenderer>();
                mirror.MirrorsMaterial = mirror.Renderer.sharedMaterial;
                MethodInfo restore = typeof(BasisSDKMirror).GetMethod("RestoreHelpers", BindingFlags.Instance | BindingFlags.NonPublic);
                restore.Invoke(mirror, null);
                Object.DestroyImmediate(go.GetComponent<BasisMeshRendererCheck>());
                restore.Invoke(mirror, null);
                restore.Invoke(mirror, null);
                BasisMeshRendererCheck check = go.GetComponent<BasisMeshRendererCheck>();
                Assert.IsNotNull(check);
                Assert.AreEqual(1, check.Check.GetInvocationList().Length);
                check.Check.Invoke(true);
                Assert.IsTrue(mirror.IsAbleToRender);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
