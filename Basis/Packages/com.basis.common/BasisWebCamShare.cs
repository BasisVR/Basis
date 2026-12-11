using System.Collections.Generic;
using UnityEngine;

namespace Basis.Scripts.Common
{
    public static class BasisWebCamShare
    {
        sealed class Holder
        {
            public int width, height, fps;
        }

        sealed class Entry
        {
            public WebCamTexture texture;
            public readonly Dictionary<object, Holder> holders = new Dictionary<object, Holder>();
            public int width, height, fps;
        }

        static readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            entries.Clear();
        }

        public static WebCamTexture Acquire(object owner, string device, int width, int height, int fps)
        {
            device ??= string.Empty;
            if (!entries.TryGetValue(device, out Entry entry) || entry.texture == null)
            {
                entry = new Entry();
                entries[device] = entry;
            }
            entry.holders[owner] = new Holder { width = width, height = height, fps = fps };
            Apply(device, entry);
            return entry.texture;
        }

        public static void Release(object owner, WebCamTexture texture)
        {
            if (texture == null)
            {
                return;
            }
            foreach (KeyValuePair<string, Entry> pair in entries)
            {
                Entry entry = pair.Value;
                if (entry.texture != texture || !entry.holders.Remove(owner))
                {
                    continue;
                }
                if (entry.holders.Count == 0)
                {
                    if (texture.isPlaying)
                    {
                        texture.Stop();
                    }
                    BasisProtectedTextures.Release(texture);
                    Object.Destroy(texture);
                    entries.Remove(pair.Key);
                }
                else
                {
                    Apply(pair.Key, entry);
                }
                return;
            }
        }

        public static int Holders(WebCamTexture texture)
        {
            foreach (Entry entry in entries.Values)
            {
                if (entry.texture == texture)
                {
                    return entry.holders.Count;
                }
            }
            return 0;
        }

        static void Apply(string device, Entry entry)
        {
            int width = 0, height = 0, fps = 0;
            foreach (Holder holder in entry.holders.Values)
            {
                width = Mathf.Max(width, holder.width);
                height = Mathf.Max(height, holder.height);
                fps = Mathf.Max(fps, holder.fps);
            }
            if (entry.texture == null)
            {
                entry.texture = new WebCamTexture(device, width, height, fps) { name = "Basis WebCam " + device, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                BasisProtectedTextures.Protect(entry.texture);
            }
            else if (width != entry.width || height != entry.height || fps != entry.fps)
            {
                if (entry.texture.isPlaying)
                {
                    entry.texture.Stop();
                }
                entry.texture.requestedWidth = width;
                entry.texture.requestedHeight = height;
                entry.texture.requestedFPS = fps;
            }
            entry.width = width;
            entry.height = height;
            entry.fps = fps;
            if (!entry.texture.isPlaying)
            {
                entry.texture.Play();
            }
        }
    }
}
