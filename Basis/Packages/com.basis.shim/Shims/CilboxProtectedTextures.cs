using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Basis.Scripts.Common;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Cilbox
{
	[AutoStaticsCleanup]
	internal static partial class CilboxProtectedTextures
	{
		const BindingFlags Statics = BindingFlags.Static | BindingFlags.NonPublic;
		const BindingFlags Publics = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public;
		[NoAutoStaticsCleanup] static readonly Dictionary<Type, HashSet<string>> redirects = new Dictionary<Type, HashSet<string>>()
		{
			{ typeof(Material), new HashSet<string>{ "get_mainTexture", "GetTexture" } },
			{ typeof(MaterialPropertyBlock), new HashSet<string>{ "GetTexture" } },
			{ typeof(Shader), new HashSet<string>{ "GetGlobalTexture" } },
			{ typeof(RenderTexture), new HashSet<string>{ "get_active" } },
			{ typeof(Texture2D), new HashSet<string>{ "ReadPixels" } },
			{ typeof(Graphics), new HashSet<string>{ "Blit" } },
			{ typeof(AsyncGPUReadback), new HashSet<string>{ "Request" } },
			{ typeof(ComputeShader), new HashSet<string>{ "SetTexture" } },
			{ typeof(Sprite), new HashSet<string>{ "get_texture", "get_associatedAlphaSplitTexture" } },
			{ typeof(Light), new HashSet<string>{ "get_cookie" } },
			{ typeof(ReflectionProbe), new HashSet<string>{ "get_texture", "get_realtimeTexture", "get_bakedTexture", "get_customBakedTexture" } },
			{ typeof(RenderSettings), new HashSet<string>{ "get_customReflectionTexture", "get_customReflection" } },
			{ typeof(CustomRenderTexture), new HashSet<string>{ "get_initializationTexture", "GetDoubleBufferRenderTexture" } },
			{ typeof(CanvasRenderer), new HashSet<string>{ "GetSecondaryTexture" } },
			{ typeof(Camera), new HashSet<string>{ "get_targetTexture", "get_activeTexture" } },
			{ typeof(UnityEngine.UI.Graphic), new HashSet<string>{ "get_mainTexture" } },
			{ typeof(UnityEngine.UI.RawImage), new HashSet<string>{ "get_texture", "get_mainTexture" } },
			{ typeof(UnityEngine.UI.Image), new HashSet<string>{ "get_mainTexture" } },
#if BASIS_HAS_MEDIAPLAYER
			{ typeof(global::BasisMediaPlayer), new HashSet<string>{ "get_" + nameof(global::BasisMediaPlayer.OutputTexture), nameof(global::BasisMediaPlayer.CaptureScreenshot), nameof(global::BasisMediaPlayer.Open), nameof(global::BasisMediaPlayer.LoadUrl) } },
#endif
		};
		[NoAutoStaticsCleanup] static readonly Dictionary<Type, HashSet<string>> blocked = new Dictionary<Type, HashSet<string>>()
		{
			{ typeof(ComputeShader), new HashSet<string>{ "SetTextureFromGlobal" } },
			{ typeof(Texture), new HashSet<string>{ "GetNativeTexturePtr" } },
#if BASIS_HAS_MEDIAPLAYER
			{ typeof(global::BasisMediaPlayer), new HashSet<string>{ nameof(global::BasisMediaPlayer.LoadPushStream), nameof(global::BasisMediaPlayer.PushVideo), nameof(global::BasisMediaPlayer.PushAudio), "get_" + nameof(global::BasisMediaPlayer.PushHandle), "get_" + nameof(global::BasisMediaPlayer.IsPushStream), nameof(global::BasisMediaPlayer.OpenResolved) } },
#endif
		};
		[NoAutoStaticsCleanup] static readonly string[] deniedPrefixes =
		{
			"BasisScreenShare",
			"Basis.Network.Core.BasisScreenShareProtocol",
			"Basis.BasisUI.HandHeldCamera.",
			"BasisHandHeldCamera",
			"BasisCamera",
			"BasisPhotogrammetry",
			"Basis.MediaPipe.",
			"Basis.Scripts.Common.BasisWebCamShare",
			"Basis.Scripts.Common.BasisProtectedTextures",
			"Cilbox.CilboxProtectedTextures",
			"UnityEngine.WebCamTexture",
			"UnityEngine.WebCamDevice",
			"UnityEngine.WebCamKind",
		};
		[NoAutoStaticsCleanup] static readonly ConditionalWeakTable<ComputeShader, Dictionary<long, Texture>> bindings = new ConditionalWeakTable<ComputeShader, Dictionary<long, Texture>>();
		static readonly Dictionary<long, RenderTexture> blankTextures = new Dictionary<long, RenderTexture>();
		static readonly HashSet<string> warned = new HashSet<string>();
		static readonly List<int> slots = new List<int>();
		internal static bool DeniedType(string sType)
		{
			for (int i = 0; i < deniedPrefixes.Length; i++)
			{
				if (sType.StartsWith(deniedPrefixes[i], StringComparison.Ordinal))
				{
					return true;
				}
			}
			return false;
		}
		internal static bool Blocks(Type declaringType, string name)
		{
			for (Type type = declaringType; type != null; type = type.BaseType)
			{
				if (blocked.TryGetValue(type, out HashSet<string> names) && names.Contains(name))
				{
					return true;
				}
			}
			return false;
		}
		internal static bool FindsTextures(Type declaringType, string name, Type[] generics)
		{
			if (declaringType != typeof(UnityEngine.Object) || !name.StartsWith("Find", StringComparison.Ordinal))
			{
				return false;
			}
			if (generics == null || generics.Length == 0)
			{
				return true;
			}
			Type found = generics[0];
			return found == null || found.IsAssignableFrom(typeof(Texture)) || typeof(Texture).IsAssignableFrom(found);
		}
		internal static bool IsRedirect(Type declaringType, string name) => declaringType != null && redirects.TryGetValue(declaringType, out HashSet<string> names) && names.Contains(name);
		internal static MethodInfo Resolve(CilboxUsage usage, Type declaringType, string name, SerializedTypeDescriptor[] parametersIn)
		{
			if (usage == null)
			{
				return null;
			}
			Type[] parameters = usage.DescriptorsToArrayOfNativeTypes(parametersIn);
			if (parameters == null)
			{
				return null;
			}
			for (int i = 0; i < parameters.Length; i++)
			{
				if (parameters[i] == null)
				{
					return null;
				}
			}
			MethodInfo original;
			try
			{
				original = declaringType.GetMethod(name, 0, Publics, null, CallingConventions.Any, parameters, null);
			}
			catch (AmbiguousMatchException)
			{
				return null;
			}
			if (original == null)
			{
				return null;
			}
			Type[] wanted = parameters;
			if (!original.IsStatic)
			{
				wanted = new Type[parameters.Length + 1];
				wanted[0] = declaringType;
				Array.Copy(parameters, 0, wanted, 1, parameters.Length);
			}
			MethodInfo wrapper = typeof(CilboxProtectedTextures).GetMethod(declaringType.Name + "_" + name, Statics, null, wanted, null);
			return wrapper != null && wrapper.ReturnType == original.ReturnType ? wrapper : null;
		}
		internal static bool MayDispatch(ComputeShader shader)
		{
			if (!bindings.TryGetValue(shader, out Dictionary<long, Texture> bound))
			{
				return true;
			}
			foreach (Texture texture in bound.Values)
			{
				if (BasisProtectedTextures.IsProtected(texture))
				{
					Warn("dispatch", "[Cilbox] A compute shader was skipped because a texture bound to it holds protected camera or screen share pixels.");
					return false;
				}
			}
			return true;
		}
		static T Pass<T>(T texture) where T : Texture => BasisProtectedTextures.IsProtected(texture) ? null : texture;
		static void Warn(string key, string message)
		{
			if (warned.Add(key))
			{
				Debug.LogWarning(message);
			}
		}
		static bool Holds(Material material)
		{
			if (material == null || !BasisProtectedTextures.Any)
			{
				return false;
			}
			material.GetTexturePropertyNameIDs(slots);
			for (int i = 0; i < slots.Count; i++)
			{
				if (BasisProtectedTextures.IsProtected(material.GetTexture(slots[i])))
				{
					return true;
				}
			}
			return false;
		}
		static void Spread(Texture source, RenderTexture destination, bool sampled, Material material = null)
		{
			if (destination != null && (BasisProtectedTextures.IsProtected(source) || (sampled && (BasisProtectedTextures.Showing || Holds(material)))))
			{
				BasisProtectedTextures.Protect(destination);
			}
		}
		static Texture Readable(Texture source)
		{
			if (!BasisProtectedTextures.IsProtected(source))
			{
				return source;
			}
			Warn("readback", "[Cilbox] A script read back a texture holding camera or screen share pixels; it got a blank one instead.");
			if (source.dimension != TextureDimension.Tex2D)
			{
				throw new InvalidOperationException("That texture holds camera or screen share pixels and cannot be read back by scripts.");
			}
			int mips = Math.Max(1, source.mipmapCount);
			long key = ((long)source.width << 40) ^ ((long)source.height << 20) ^ ((long)source.graphicsFormat << 4) ^ mips;
			if (blankTextures.TryGetValue(key, out RenderTexture blank) && blank != null)
			{
				return blank;
			}
			if (blankTextures.Count >= 8)
			{
				foreach (RenderTexture old in blankTextures.Values)
				{
					if (old != null)
					{
						old.Release();
						UnityEngine.Object.Destroy(old);
					}
				}
				blankTextures.Clear();
			}
			blank = new RenderTexture(new RenderTextureDescriptor(source.width, source.height, source.graphicsFormat, 0) { useMipMap = mips > 1, autoGenerateMips = false, mipCount = mips }) { name = "Cilbox Blank Readback", hideFlags = HideFlags.HideAndDontSave };
			blank.Create();
			RenderTexture active = RenderTexture.active;
			for (int mip = 0; mip < mips; mip++)
			{
				Graphics.SetRenderTarget(blank, mip);
				GL.Clear(true, true, Color.clear);
			}
			RenderTexture.active = active;
			blankTextures[key] = blank;
			return blank;
		}
		static Texture Material_get_mainTexture(Material material) => Pass(material.mainTexture);
		static Texture Material_GetTexture(Material material, string name) => Pass(material.GetTexture(name));
		static Texture Material_GetTexture(Material material, int nameID) => Pass(material.GetTexture(nameID));
		static Texture MaterialPropertyBlock_GetTexture(MaterialPropertyBlock block, string name) => Pass(block.GetTexture(name));
		static Texture MaterialPropertyBlock_GetTexture(MaterialPropertyBlock block, int nameID) => Pass(block.GetTexture(nameID));
		[NoAutoStaticsCleanup] static readonly HashSet<string> sharedGlobals = new HashSet<string>{ "_APVResL0_L1Rx", "_APVResL1G_L1Ry", "_APVResL1B_L1Rz", "_APVResL2_0", "_APVResL2_1", "_APVResL2_2", "_APVResL2_3", "_Udon_LTCGI_Texture_LOD0", "_Udon_LTCGI_Texture_LOD0_arr" };
		static HashSet<int> sharedGlobalIds;
		static bool SharedGlobal(string name) => name != null && sharedGlobals.Contains(name);
		static bool SharedGlobal(int nameID)
		{
			if (sharedGlobalIds == null)
			{
				sharedGlobalIds = new HashSet<int>();
				foreach (string name in sharedGlobals)
				{
					sharedGlobalIds.Add(Shader.PropertyToID(name));
				}
			}
			return sharedGlobalIds.Contains(nameID);
		}
		static Texture Global(Texture texture, bool shared) => texture is RenderTexture && !shared ? null : Pass(texture);
		static Texture Shader_GetGlobalTexture(string name) => Global(Shader.GetGlobalTexture(name), SharedGlobal(name));
		static Texture Shader_GetGlobalTexture(int nameID) => Global(Shader.GetGlobalTexture(nameID), SharedGlobal(nameID));
		static RenderTexture RenderTexture_get_active() => Pass(RenderTexture.active);
		static void Texture2D_ReadPixels(Texture2D texture, Rect source, int destX, int destY) => Texture2D_ReadPixels(texture, source, destX, destY, true);
		static void Texture2D_ReadPixels(Texture2D texture, Rect source, int destX, int destY, bool recalculateMipMaps)
		{
			if (ReferenceEquals(texture, null))
			{
				throw new NullReferenceException();
			}
			RenderTexture active = RenderTexture.active;
			if (active == null)
			{
				Warn("screen", "[Cilbox] Texture2D.ReadPixels from the screen is not allowed; set RenderTexture.active to your own render texture first.");
				return;
			}
			if (BasisProtectedTextures.IsProtected(active))
			{
				Warn("readpixels", "[Cilbox] Texture2D.ReadPixels was skipped: the active render texture holds camera or screen share pixels.");
				return;
			}
			texture.ReadPixels(source, destX, destY, recalculateMipMaps);
		}
		static void Graphics_Blit(Texture source, RenderTexture dest)
		{
			Graphics.Blit(source, dest);
			Spread(source, dest, false);
		}
		static void Graphics_Blit(Texture source, RenderTexture dest, Vector2 scale, Vector2 offset)
		{
			Graphics.Blit(source, dest, scale, offset);
			Spread(source, dest, false);
		}
		static void Graphics_Blit(Texture source, RenderTexture dest, int sourceDepthSlice, int destDepthSlice)
		{
			Graphics.Blit(source, dest, sourceDepthSlice, destDepthSlice);
			Spread(source, dest, false);
		}
		static void Graphics_Blit(Texture source, RenderTexture dest, Vector2 scale, Vector2 offset, int sourceDepthSlice, int destDepthSlice)
		{
			Graphics.Blit(source, dest, scale, offset, sourceDepthSlice, destDepthSlice);
			Spread(source, dest, false);
		}
		static void Graphics_Blit(Texture source, RenderTexture dest, Material mat)
		{
			Graphics.Blit(source, dest, mat);
			Spread(source, dest, true, mat);
		}
		static void Graphics_Blit(Texture source, Material mat)
		{
			RenderTexture dest = RenderTexture.active;
			Graphics.Blit(source, mat);
			Spread(source, dest, true, mat);
		}
		static void Graphics_Blit(Texture source, RenderTexture dest, Material mat, int pass)
		{
			Graphics.Blit(source, dest, mat, pass);
			Spread(source, dest, true, mat);
		}
		static void Graphics_Blit(Texture source, RenderTexture dest, Material mat, int pass, int destDepthSlice)
		{
			Graphics.Blit(source, dest, mat, pass, destDepthSlice);
			Spread(source, dest, true, mat);
		}
		static void Graphics_Blit(Texture source, Material mat, int pass)
		{
			RenderTexture dest = RenderTexture.active;
			Graphics.Blit(source, mat, pass);
			Spread(source, dest, true, mat);
		}
		static void Graphics_Blit(Texture source, Material mat, int pass, int destDepthSlice)
		{
			RenderTexture dest = RenderTexture.active;
			Graphics.Blit(source, mat, pass, destDepthSlice);
			Spread(source, dest, true, mat);
		}
		static AsyncGPUReadbackRequest AsyncGPUReadback_Request(ComputeBuffer src, Action<AsyncGPUReadbackRequest> callback) => AsyncGPUReadback.Request(src, callback);
		static AsyncGPUReadbackRequest AsyncGPUReadback_Request(ComputeBuffer src, int size, int offset, Action<AsyncGPUReadbackRequest> callback) => AsyncGPUReadback.Request(src, size, offset, callback);
		static AsyncGPUReadbackRequest AsyncGPUReadback_Request(GraphicsBuffer src, Action<AsyncGPUReadbackRequest> callback) => AsyncGPUReadback.Request(src, callback);
		static AsyncGPUReadbackRequest AsyncGPUReadback_Request(GraphicsBuffer src, int size, int offset, Action<AsyncGPUReadbackRequest> callback) => AsyncGPUReadback.Request(src, size, offset, callback);
		static AsyncGPUReadbackRequest AsyncGPUReadback_Request(Texture src, int mipIndex, Action<AsyncGPUReadbackRequest> callback) => AsyncGPUReadback.Request(Readable(src), mipIndex, callback);
		static AsyncGPUReadbackRequest AsyncGPUReadback_Request(Texture src, int mipIndex, TextureFormat dstFormat, Action<AsyncGPUReadbackRequest> callback) => AsyncGPUReadback.Request(Readable(src), mipIndex, dstFormat, callback);
		static AsyncGPUReadbackRequest AsyncGPUReadback_Request(Texture src, int mipIndex, UnityEngine.Experimental.Rendering.GraphicsFormat dstFormat, Action<AsyncGPUReadbackRequest> callback) => AsyncGPUReadback.Request(Readable(src), mipIndex, dstFormat, callback);
		static AsyncGPUReadbackRequest AsyncGPUReadback_Request(Texture src, int mipIndex, int x, int width, int y, int height, int z, int depth, Action<AsyncGPUReadbackRequest> callback) => AsyncGPUReadback.Request(Readable(src), mipIndex, x, width, y, height, z, depth, callback);
		static AsyncGPUReadbackRequest AsyncGPUReadback_Request(Texture src, int mipIndex, int x, int width, int y, int height, int z, int depth, TextureFormat dstFormat, Action<AsyncGPUReadbackRequest> callback) => AsyncGPUReadback.Request(Readable(src), mipIndex, x, width, y, height, z, depth, dstFormat, callback);
		static AsyncGPUReadbackRequest AsyncGPUReadback_Request(Texture src, int mipIndex, int x, int width, int y, int height, int z, int depth, UnityEngine.Experimental.Rendering.GraphicsFormat dstFormat, Action<AsyncGPUReadbackRequest> callback) => AsyncGPUReadback.Request(Readable(src), mipIndex, x, width, y, height, z, depth, dstFormat, callback);
		static void Bind(ComputeShader shader, int kernelIndex, int nameID, Texture texture)
		{
			if (ReferenceEquals(shader, null))
			{
				throw new NullReferenceException();
			}
			Dictionary<long, Texture> bound = bindings.GetOrCreateValue(shader);
			bound[((long)kernelIndex << 32) | (uint)nameID] = texture;
		}
		static void ComputeShader_SetTexture(ComputeShader shader, int kernelIndex, int nameID, Texture texture)
		{
			Bind(shader, kernelIndex, nameID, texture);
			shader.SetTexture(kernelIndex, nameID, texture);
		}
		static void ComputeShader_SetTexture(ComputeShader shader, int kernelIndex, string name, Texture texture) => ComputeShader_SetTexture(shader, kernelIndex, Shader.PropertyToID(name), texture);
		static void ComputeShader_SetTexture(ComputeShader shader, int kernelIndex, int nameID, Texture texture, int mipLevel)
		{
			Bind(shader, kernelIndex, nameID, texture);
			shader.SetTexture(kernelIndex, nameID, texture, mipLevel);
		}
		static void ComputeShader_SetTexture(ComputeShader shader, int kernelIndex, string name, Texture texture, int mipLevel) => ComputeShader_SetTexture(shader, kernelIndex, Shader.PropertyToID(name), texture, mipLevel);
		static void ComputeShader_SetTexture(ComputeShader shader, int kernelIndex, int nameID, RenderTexture texture, int mipLevel, RenderTextureSubElement element)
		{
			Bind(shader, kernelIndex, nameID, texture);
			shader.SetTexture(kernelIndex, nameID, texture, mipLevel, element);
		}
		static void ComputeShader_SetTexture(ComputeShader shader, int kernelIndex, string name, RenderTexture texture, int mipLevel, RenderTextureSubElement element) => ComputeShader_SetTexture(shader, kernelIndex, Shader.PropertyToID(name), texture, mipLevel, element);
		static Texture2D Sprite_get_texture(Sprite sprite) => Pass(sprite.texture);
		static Texture2D Sprite_get_associatedAlphaSplitTexture(Sprite sprite) => Pass(sprite.associatedAlphaSplitTexture);
		static Texture Light_get_cookie(Light light) => Pass(light.cookie);
		static Texture ReflectionProbe_get_texture(ReflectionProbe probe) => Pass(probe.texture);
		static RenderTexture ReflectionProbe_get_realtimeTexture(ReflectionProbe probe) => Pass(probe.realtimeTexture);
		static Texture ReflectionProbe_get_bakedTexture(ReflectionProbe probe) => Pass(probe.bakedTexture);
		static Texture ReflectionProbe_get_customBakedTexture(ReflectionProbe probe) => Pass(probe.customBakedTexture);
		static Texture RenderSettings_get_customReflectionTexture() => Pass(RenderSettings.customReflectionTexture);
		static Cubemap RenderSettings_get_customReflection() => Pass(RenderSettings.customReflectionTexture as Cubemap);
		static Texture CustomRenderTexture_get_initializationTexture(CustomRenderTexture texture) => Pass(texture.initializationTexture);
		static RenderTexture CustomRenderTexture_GetDoubleBufferRenderTexture(CustomRenderTexture texture) => BasisProtectedTextures.IsProtected(texture) ? null : Pass(texture.GetDoubleBufferRenderTexture());
		static Texture2D CanvasRenderer_GetSecondaryTexture(CanvasRenderer renderer, int index) => Pass(renderer.GetSecondaryTexture(index));
		static RenderTexture Camera_get_activeTexture(Camera camera) => Pass(camera.activeTexture);
		static RenderTexture Camera_get_targetTexture(Camera camera) => Pass(camera.targetTexture);
		static Texture Graphic_get_mainTexture(UnityEngine.UI.Graphic graphic) => Pass(graphic.mainTexture);
		static Texture RawImage_get_mainTexture(UnityEngine.UI.RawImage image) => Pass(image.mainTexture);
		static Texture RawImage_get_texture(UnityEngine.UI.RawImage image) => Pass(image.texture);
		static Texture Image_get_mainTexture(UnityEngine.UI.Image image) => Pass(image.mainTexture);
#if BASIS_HAS_MEDIAPLAYER
		static bool ScreenUrl(string url) => !string.IsNullOrEmpty(url) && (url.TrimStart().StartsWith(BasisMediaNative.PushScheme, StringComparison.OrdinalIgnoreCase) || BasisMediaUrlRouter.IsInternalUrl(url.TrimStart()));
		static void CheckUrl(string url)
		{
			if (ScreenUrl(url))
			{
				throw new InvalidOperationException("Scripts cannot open screen shares or pushed streams on a media player.");
			}
		}
		static Texture BasisMediaPlayer_get_OutputTexture(global::BasisMediaPlayer player) => player.IsPushStream ? null : Pass(player.OutputTexture);
		static void BasisMediaPlayer_CaptureScreenshot(global::BasisMediaPlayer player, string relativePath, Action<string, Exception> onComplete)
		{
			if (player.IsPushStream || BasisProtectedTextures.IsProtected(player.OutputTexture))
			{
				onComplete?.Invoke(null, new InvalidOperationException("Screen shares cannot be captured by scripts."));
				return;
			}
			player.CaptureScreenshot(relativePath, onComplete);
		}
		static void BasisMediaPlayer_Open(global::BasisMediaPlayer player, string sourceUrl)
		{
			CheckUrl(sourceUrl);
			player.Open(sourceUrl);
		}
		static void BasisMediaPlayer_Open(global::BasisMediaPlayer player, string sourceUrl, string sourceAudioUrl)
		{
			CheckUrl(sourceUrl);
			CheckUrl(sourceAudioUrl);
			player.Open(sourceUrl, sourceAudioUrl);
		}
		static void BasisMediaPlayer_LoadUrl(global::BasisMediaPlayer player, string sourceUrl)
		{
			CheckUrl(sourceUrl);
			player.LoadUrl(sourceUrl);
		}
#endif
	}
}
