using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Basis.Scripts.Common
{
    [AutoStaticsCleanup]
    public static partial class BasisProtectedTextures
    {
        static readonly HashSet<Texture> held = new HashSet<Texture>(), live = new HashSet<Texture>(), followed = new HashSet<Texture>();
        static readonly List<Texture> dead = new List<Texture>();
        static bool hooked;
        static int pruneAt = 256;
        [NoAutoStaticsCleanup] static readonly Action<ScriptableRenderContext, Camera> rendered = (context, camera) => Rendered(camera);
        [NoAutoStaticsCleanup] static readonly Action<CustomRenderTexture, int> updated = (texture, count) => Updated(texture);
        public static void Protect(Texture texture)
        {
            if (texture == null)
            {
                return;
            }
            if (held.Add(texture) && held.Count > pruneAt)
            {
                Prune(held);
                pruneAt = Math.Max(256, held.Count * 2);
            }
        }
        public static void ProtectLive(Texture texture)
        {
            if (texture == null)
            {
                return;
            }
            Protect(texture);
            if (live.Add(texture))
            {
                Hook();
            }
        }
        public static void Release(Texture texture)
        {
            if (ReferenceEquals(texture, null))
            {
                return;
            }
            held.Remove(texture);
            live.Remove(texture);
            followed.Remove(texture);
        }
        public static void Follow(Texture source, Texture destination)
        {
            if (destination == null)
            {
                return;
            }
            if (IsProtected(source))
            {
                if (live.Contains(source))
                {
                    ProtectLive(destination);
                }
                else
                {
                    Protect(destination);
                }
                followed.Add(destination);
            }
            else if (followed.Remove(destination))
            {
                held.Remove(destination);
                live.Remove(destination);
            }
        }
        public static void Unfollow(Texture destination)
        {
            if (destination != null && followed.Remove(destination))
            {
                held.Remove(destination);
                live.Remove(destination);
            }
        }
        public static bool IsProtected(Texture texture) => texture != null && held.Contains(texture);
        public static bool Any => held.Count > 0;
        public static bool Showing
        {
            get
            {
                if (live.Count == 0)
                {
                    return false;
                }
                Prune(live);
                return live.Count > 0;
            }
        }
        static void Prune(HashSet<Texture> set)
        {
            dead.Clear();
            foreach (Texture texture in set)
            {
                if (texture == null)
                {
                    dead.Add(texture);
                }
            }
            for (int i = 0; i < dead.Count; i++)
            {
                held.Remove(dead[i]);
                live.Remove(dead[i]);
                followed.Remove(dead[i]);
            }
            dead.Clear();
        }
        static void Hook()
        {
            if (hooked)
            {
                return;
            }
            hooked = true;
            RenderPipelineManager.endCameraRendering -= rendered;
            RenderPipelineManager.endCameraRendering += rendered;
            CustomRenderTextureManager.updateTriggered -= updated;
            CustomRenderTextureManager.updateTriggered += updated;
        }
        static void Unhook()
        {
            hooked = false;
            RenderPipelineManager.endCameraRendering -= rendered;
            CustomRenderTextureManager.updateTriggered -= updated;
        }
        static void Rendered(Camera camera)
        {
            if (!Showing)
            {
                Unhook();
                return;
            }
            if (camera != null)
            {
                Protect(camera.targetTexture);
            }
        }
        static void Updated(CustomRenderTexture texture)
        {
            if (!Showing)
            {
                Unhook();
                return;
            }
            Protect(texture);
        }
    }
}
