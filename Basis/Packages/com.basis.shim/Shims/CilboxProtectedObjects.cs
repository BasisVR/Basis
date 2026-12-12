using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using Basis.Scripts.BasisSdk;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Networking;
using Basis.Scripts.Networking.Receivers;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Cilbox
{
	[AutoStaticsCleanup]
	internal static partial class CilboxProtectedObjects
	{
		const BindingFlags Statics = BindingFlags.Static | BindingFlags.NonPublic;
		const int MaxScenes = 16;
		static readonly Scene[] sceneKeys = new Scene[MaxScenes];
		static readonly bool[] sceneWorld = new bool[MaxScenes];
		static int sceneCount;
		static readonly List<Transform> parentedPlayers = new List<Transform>();
		static readonly HashSet<EntityId> warned = new HashSet<EntityId>();
		static int playersFrame = -1;
		static bool hooked;
		[NoAutoStaticsCleanup] static readonly UnityEngine.Events.UnityAction<Scene, LoadSceneMode> loadedHandler = (scene, mode) => sceneCount = 0;
		[NoAutoStaticsCleanup] static readonly UnityEngine.Events.UnityAction<Scene> unloadedHandler = scene => sceneCount = 0;
		[NoAutoStaticsCleanup] static readonly HashSet<string> mutators = new HashSet<string>(StringComparer.Ordinal)
		{
			"StartCoroutine", "StopCoroutine", "StopAllCoroutines", "CancelInvoke",
			"SetParent", "SetPositionAndRotation", "SetLocalPositionAndRotation", "Translate", "Rotate", "RotateAround", "LookAt",
			"SetAsFirstSibling", "SetAsLastSibling", "SetSiblingIndex", "DetachChildren",
			"SetInsetAndSizeFromParentEdge", "SetSizeWithCurrentAnchors", "ForceUpdateRectTransforms",
		};
		const int Classified = 1, BasisUi = 2, HostOwned = 4;
		static readonly Dictionary<EntityId, int> owners = new Dictionary<EntityId, int>();
		static int ownersFrame = -1;

		internal static bool GuardsReceiver(Type declaringType, string name)
		{
			if (declaringType == null || declaringType.IsValueType || name == ConstructorInfo.ConstructorName || name == ConstructorInfo.TypeConstructorName)
			{
				return false;
			}
			if (UiType(declaringType))
			{
				return !Reads(name);
			}
			if (declaringType == typeof(Transform) || declaringType == typeof(RectTransform) || declaringType == typeof(Component) || declaringType == typeof(Behaviour) || declaringType == typeof(MonoBehaviour) || declaringType == typeof(UnityEngine.Object))
			{
				return name.StartsWith("set_", StringComparison.Ordinal) || mutators.Contains(name);
			}
			return false;
		}

		static bool Reads(string name)
		{
			return name.StartsWith("get_", StringComparison.Ordinal) || name.StartsWith("Get", StringComparison.Ordinal) || name.StartsWith("Is", StringComparison.Ordinal) || name.StartsWith("Has", StringComparison.Ordinal) || name.StartsWith("Find", StringComparison.Ordinal) || name.StartsWith("Compare", StringComparison.Ordinal) || name == "ToString" || name == "Equals";
		}

		static bool UiType(Type type)
		{
			for (; type.DeclaringType != null; type = type.DeclaringType)
			{
			}
			string space = type.Namespace;
			return space == "UnityEngine.UI" || space == "TMPro" || space == "UnityEngine.EventSystems" || type == typeof(Canvas) || type == typeof(CanvasGroup) || type == typeof(CanvasRenderer);
		}

		internal static bool Guard(CilboxUsage usage, Type declaringType, string name, SerializedTypeDescriptor[] parametersIn, SerializedTypeDescriptor[] genericArgumentsIn, string fullSignature, out MethodInfo mi)
		{
			mi = null;
			if (usage == null)
			{
				return true;
			}
			Type[] parameters = usage.DescriptorsToArrayOfNativeTypes(parametersIn);
			Type[] generics = genericArgumentsIn == null ? Type.EmptyTypes : usage.DescriptorsToArrayOfNativeTypes(genericArgumentsIn);
			if (!(usage.InternalGetNativeMethodFromTypeAndNameNoSecurity(declaringType, name, parameters, generics, fullSignature) is MethodInfo method) || method.IsStatic)
			{
				return true;
			}
			for (int i = 0; i < parameters.Length; i++)
			{
				if (!usage.CheckTypeSecurityRecursive(parameters[i]))
				{
					return false;
				}
			}
			for (int i = 0; i < generics.Length; i++)
			{
				if (!usage.CheckTypeSecurityRecursive(generics[i]))
				{
					return false;
				}
			}
			if (!usage.CheckTypeSecurityRecursive(method.ReturnType))
			{
				return false;
			}
			mi = new CilboxGuardedMethod(method, UiType(declaringType));
			return true;
		}

		internal static bool RefusesReceiver(object receiver, bool ui, string member)
		{
			Transform transform = receiver is Component component ? (component != null ? component.transform : null) : receiver is GameObject gameObject ? (gameObject != null ? gameObject.transform : null) : null;
			if (transform == null)
			{
				return false;
			}
			if (ownersFrame != Time.frameCount)
			{
				ownersFrame = Time.frameCount;
				owners.Clear();
			}
			EntityId id = transform.GetEntityId();
			if (!owners.TryGetValue(id, out int owner))
			{
				owner = Owner(transform);
				owners[id] = owner;
			}
			if ((owner & (ui ? HostOwned : BasisUi)) == 0)
			{
				return false;
			}
			if (warned.Add(id))
			{
				Debug.LogWarning($"[Cilbox] A script tried to use {member} on '{transform.name}', which belongs to Basis or a player. Refused.");
			}
			return true;
		}

		static int Owner(Transform transform)
		{
			if (transform.GetComponentInParent<BasisContentBase>(true) != null)
			{
				return Classified;
			}
			if (transform.GetComponentInParent<Basis.BasisUI.IAddressableInstance>(true) != null)
			{
				return Classified | BasisUi | HostOwned;
			}
			if (!WorldScene(transform.gameObject) || transform.GetComponentInParent<BasisPlayer>(true) != null)
			{
				return Classified | HostOwned;
			}
			return Classified;
		}

		internal static bool IsRedirect(Type declaringType, string name)
		{
			if (declaringType == typeof(GameObject)) return name == nameof(GameObject.SetActive);
			return declaringType == typeof(UnityEngine.Object) && (name == nameof(UnityEngine.Object.Destroy) || name == nameof(UnityEngine.Object.DestroyImmediate));
		}

		internal static MethodInfo Resolve(CilboxUsage usage, Type declaringType, string name, SerializedTypeDescriptor[] parametersIn)
		{
			if (usage == null) return null;
			Type[] parameters = usage.DescriptorsToArrayOfNativeTypes(parametersIn);
			if (parameters == null) return null;
			for (int i = 0; i < parameters.Length; i++)
			{
				if (parameters[i] == null) return null;
			}
			if (declaringType == typeof(GameObject))
			{
				return parameters.Length == 1 && parameters[0] == typeof(bool) ? typeof(CilboxProtectedObjects).GetMethod(nameof(SetActive), Statics, null, new[] { typeof(GameObject), typeof(bool) }, null) : null;
			}
			return typeof(CilboxProtectedObjects).GetMethod(name, Statics, null, parameters, null);
		}

		internal static void SetActive(GameObject gameObject, bool value)
		{
			if (ReferenceEquals(gameObject, null)) throw new NullReferenceException();
			if (gameObject.activeSelf == value) return;
			if (Refused(gameObject)) return;
			gameObject.SetActive(value);
		}

		internal static void Destroy(UnityEngine.Object target)
		{
			if (!Refused(target)) UnityEngine.Object.Destroy(target);
		}

		internal static void Destroy(UnityEngine.Object target, float delay)
		{
			if (!Refused(target)) UnityEngine.Object.Destroy(target, delay);
		}

		internal static void DestroyImmediate(UnityEngine.Object target)
		{
			if (!Refused(target)) UnityEngine.Object.DestroyImmediate(target);
		}

		internal static void DestroyImmediate(UnityEngine.Object target, bool allowDestroyingAssets)
		{
			if (!Refused(target)) UnityEngine.Object.DestroyImmediate(target, allowDestroyingAssets);
		}

		static bool Refused(UnityEngine.Object target)
		{
			if (target == null) return false;
			Transform transform = target is GameObject gameObject ? gameObject.transform : target is Component component ? component.transform : null;
			if (ReferenceEquals(transform, null) || !Protected(transform)) return false;
			if (warned.Add(transform.GetEntityId())) Debug.LogWarning($"[Cilbox] A script tried to change or destroy '{transform.name}', which belongs to Basis or a player. Refused.");
			return true;
		}

		internal static bool Protected(Transform transform)
		{
			BasisContentBase content = transform.GetComponentInParent<BasisContentBase>(true);
			if (content == null)
			{
				if (!WorldScene(transform.gameObject)) return true;
				if (transform.GetComponentInParent<BasisPlayer>(true) != null) return true;
			}
			if (playersFrame != Time.frameCount) RefreshPlayers();
			for (int i = 0; i < parentedPlayers.Count; i++)
			{
				Transform player = parentedPlayers[i];
				if (player == null) continue;
				if (player.IsChildOf(transform)) return true;
				if (transform.IsChildOf(player) && (content == null || !content.transform.IsChildOf(player))) return true;
			}
			return false;
		}

		static bool WorldScene(GameObject gameObject)
		{
			Scene scene = gameObject.scene;
			for (int i = 0; i < sceneCount; i++)
			{
				if (sceneKeys[i] == scene) return sceneWorld[i];
			}
			if (!hooked)
			{
				hooked = true;
				SceneManager.sceneLoaded -= loadedHandler;
				SceneManager.sceneUnloaded -= unloadedHandler;
				SceneManager.sceneLoaded += loadedHandler;
				SceneManager.sceneUnloaded += unloadedHandler;
			}
			bool world = BasisContent.TryResolve(gameObject, out BasisContentBase content) && content is BasisScene;
			if (sceneCount == MaxScenes) sceneCount = 0;
			sceneKeys[sceneCount] = scene;
			sceneWorld[sceneCount++] = world;
			return world;
		}

		static void RefreshPlayers()
		{
			playersFrame = Time.frameCount;
			parentedPlayers.Clear();
			BasisLocalPlayer local = BasisLocalPlayer.Instance;
			if (local != null && local.transform.parent != null) parentedPlayers.Add(local.transform);
			BasisNetworkReceiver[] receivers = BasisNetworkPlayers.ReceiversSnapshot;
			int count = Math.Min(BasisNetworkPlayers.ReceiverCount, receivers.Length);
			for (int i = 0; i < count; i++)
			{
				Transform mouth = receivers[i] != null && receivers[i].RemotePlayer != null ? receivers[i].RemotePlayer.MouthTransform : null;
				if (mouth != null && mouth.parent != null) parentedPlayers.Add(mouth);
			}
		}
	}

	internal sealed class CilboxGuardedMethod : MethodInfo
	{
		readonly MethodInfo inner;
		readonly bool ui;
		readonly object refused;

		internal CilboxGuardedMethod(MethodInfo inner, bool ui)
		{
			this.inner = inner;
			this.ui = ui;
			Type type = inner.ReturnType;
			refused = type != typeof(void) && type.IsValueType && !type.ContainsGenericParameters ? Activator.CreateInstance(type) : null;
		}

		public override object Invoke(object obj, BindingFlags invokeAttr, Binder binder, object[] parameters, CultureInfo culture)
		{
			if (CilboxProtectedObjects.RefusesReceiver(obj, ui, inner.Name))
			{
				return refused;
			}
			return inner.Invoke(obj, invokeAttr, binder, parameters, culture);
		}

		public override Type ReturnType => inner.ReturnType;
		public override ParameterInfo ReturnParameter => inner.ReturnParameter;
		public override ICustomAttributeProvider ReturnTypeCustomAttributes => inner.ReturnTypeCustomAttributes;
		public override MethodAttributes Attributes => inner.Attributes;
		public override CallingConventions CallingConvention => inner.CallingConvention;
		public override RuntimeMethodHandle MethodHandle => inner.MethodHandle;
		public override Type DeclaringType => inner.DeclaringType;
		public override Type ReflectedType => inner.ReflectedType;
		public override string Name => inner.Name;
		public override bool IsGenericMethod => inner.IsGenericMethod;
		public override bool IsGenericMethodDefinition => inner.IsGenericMethodDefinition;
		public override bool ContainsGenericParameters => inner.ContainsGenericParameters;
		public override int MetadataToken => inner.MetadataToken;
		public override Module Module => inner.Module;
		public override Type[] GetGenericArguments() => inner.GetGenericArguments();
		public override MethodInfo GetBaseDefinition() => inner.GetBaseDefinition();
		public override ParameterInfo[] GetParameters() => inner.GetParameters();
		public override MethodImplAttributes GetMethodImplementationFlags() => inner.GetMethodImplementationFlags();
		public override object[] GetCustomAttributes(bool inherit) => inner.GetCustomAttributes(inherit);
		public override object[] GetCustomAttributes(Type attributeType, bool inherit) => inner.GetCustomAttributes(attributeType, inherit);
		public override bool IsDefined(Type attributeType, bool inherit) => inner.IsDefined(attributeType, inherit);
		public override string ToString() => inner.ToString();
	}
}
