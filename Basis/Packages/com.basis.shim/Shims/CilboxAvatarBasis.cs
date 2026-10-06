using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using System.Collections.Generic;
using System;

namespace Cilbox
{
	[AutoStaticsCleanup]
	[CilboxTarget]
	public partial class CilboxAvatarBasis : CilboxBasisCommon
	{

		static readonly HashSet<string> extraWhiteListType = new HashSet<string>(){
			// Avatar-specific Basis shim types
			"Basis.Shims.BasisNet*", // Restrictive, only used as a type and for events.
			"Basis.Scripts.Networking.Behaviour.BasisNetworkAvatarBehaviour",
			"Basis.Shims.BasisAvatarShim",
			"Basis.Shims.BasisAvatarShim+OnReady",
			"Basis.Shims.BasisAvatarShim+AvatarReadyEvent",
			"Basis.Shims.BasisCilboxInstantiateShim",
			"Basis.Shims.BasisJiggleEventShim", // Restrictive, see method whitelist.
			"Basis.Shims.BasisContactEventShim",
			"Basis.Shims.BasisPermissionEventShim", // Restrictive, see method whitelist.
			"Basis.Shims.BasisGraphicsSettingsEventShim", // Restrictive, see method whitelist.
			"Basis.Shims.BasisPlatformEventShim", // Restrictive, see method whitelist.
			"Basis.Shims.BasisLanguageEventShim", // Restrictive, see method whitelist.
			"Basis.Shims.BasisDebugPropsShim",
			"Basis.Shims.BasisPlayspaceInputShim", // Restrictive, see method whitelist.
			"Basis.Shims.BasisPlayerInputBlend",
			"Basis.Shims.BasisGrabShim",
			"Basis.Shims.BasisLockShim",
			"Basis.Shims.BasisPlayerLock",
			"Basis.Shims.BasisLockResult",
			"Basis.Shims.BasisHandBlockShim",
			"Basis.Shims.BasisHandBlock",
			"Basis.Shims.BasisEyeTrackingShim", // Only reads the gaze of the player wearing the avatar.
			"Basis.Shims.BasisEyeGazeSource",
			"Basis.Shims.BasisSettingRequestShim",
			"Basis.Shims.BasisSettingRequestResult",
			"Basis.Shims.BasisSettingFavouritesShim",
			"Basis.Shims.BasisKeyboardShim", // Only opens for the player wearing the avatar.
			"Basis.Shims.BasisKeyboardContent",
			// Input reads only reach the player wearing the avatar; remote copies read nothing.
			// The desktop and controller shims stay world only; BasisLocalInputShim is the gated door.
			"Basis.Shims.BasisInputShim",
			"Basis.Shims.BasisInputRequest",
			"Basis.Shims.BasisInputMouseAxis",
			"Basis.Shims.BasisInputGamepadControl",
			"Basis.Shims.BasisInputControllerAxis",
			"Basis.Shims.BasisLocalInputShim",
			"Basis.Shims.BasisControllerHand",
			"Basis.Shims.BasisControllerButton",
			"UnityEngine.InputSystem.Key",
			// Bulk transform / blendshape get-set-copy. The prop and scene boxes pick these up
			// from their blanket "Basis.Shims.*"; the avatar box enumerates, so they need naming.
			// They grant no authority a script does not already have on a Transform or a
			// SkinnedMeshRenderer it holds — only the per-call reflection overhead changes.
			"Basis.Shims.BasisTransformSyncShim",
			"Basis.Shims.BasisBlendShapeSyncShim",
			"Basis.Shims.BasisTransformBatchShim",
			"Basis.Shims.BasisVectorArrayShim",
			"Basis.Shims.BasisSphereCastShim",
			"Basis.Shims.BasisRendererRayShim",
			"Basis.Shims.BasisRendererRayGpuShim",
			"Basis.Shims.BasisBinaryShim",
			"Basis.Shims.BasisCompressionShim",
			"Basis.Shims.BasisHashShim",
			"Basis.Shims.BasisSaveShim",
			"Basis.Shims.BasisServerStorageShim",
			"Basis.Shims.BasisServerStorageResult",
			"Basis.Shims.BasisHapticsShim", // Only buzzes the player wearing the avatar.
			"Basis.Shims.BasisHapticHand",
			"Basis.Shims.BasisPoseOverrideShim", // Only poses the player wearing the avatar.
			"Basis.Shims.BasisRemotePoseShim", // Only poses the remote player wearing the avatar, on this client.
			"Basis.Shims.BasisLocalPoseShim", // Only reads the local player when the avatar is worn locally.
			"Basis.Shims.BasisSharedRandomShim",
			"Basis.Shims.BasisComputeShim",
			"Basis.Shims.BasisAudioRoutingShim", // Only routes the avatar's own sources, to the Avatars group.
			"Basis.Shims.BasisSteamAudioShim",
			"Basis.Shims.BasisStatsShim",
			"Basis.Shims.BasisMenuShim",
			"Basis.Shims.BasisMenuPage",
			"Basis.Shims.BasisMenuItem",
			"Basis.Shims.BasisScriptBus",
			"Basis.Shims.BasisScriptTarget",
			"Basis.Shims.BasisScriptMessage",
			"Basis.Shims.BasisScriptReference",
			"Basis.Shims.BasisSharedTransform",
			"Basis.Shims.BasisSharedTexture",
			"Basis.Shims.BasisJson",
			"Basis.Shims.BasisJsonNode",
			"Basis.Shims.BasisUIExtensions",
			"Basis.Shims.BasisIKShim",
			"Basis.Shims.BasisIKBatch",
			"Basis.Shims.BasisIKLimb",
			"Basis.Shims.BasisIKArm",
			"Basis.Shims.BasisIKChain",
		};

		static readonly HashSet<string> extraWhiteListFields = new HashSet<string>(){
			"Basis.Shims.BasisAvatarShim.Animator",
			"Basis.Shims.BasisAvatarShim.FaceVisemeMesh",
			"Basis.Shims.BasisAvatarShim.FaceBlinkMesh",
			"Basis.Shims.BasisAvatarShim.AvatarEyePosition",
			"Basis.Shims.BasisAvatarShim.AvatarMouthPosition",
			"Basis.Shims.BasisAvatarShim.FaceVisemeMovement",
			"Basis.Shims.BasisAvatarShim.BlinkViseme",
			"Basis.Shims.BasisAvatarShim.laughterBlendTarget",
			"Basis.Shims.BasisAvatarShim.AnimatorHumanScale",
			"Basis.Shims.BasisAvatarShim.IsOwnedLocally",
			"Basis.Shims.BasisAvatarShim.HumanScale",
			"Basis.Scripts.BasisSdk.BasisProcessingAvatarOptions.doNotAutoRenameBones",
		};

		static readonly Dictionary<Type, HashSet<string>> extraMethodWhitelist = new Dictionary<Type, HashSet<string>>()
		{
			// Jiggle grab/touch events — this is what lets an avatar react to being handled. Fetching
			// the component is the opt-in; the callbacks are resolved by name off the script itself.
			{ typeof(Basis.Shims.BasisJiggleEventShim), new HashSet<string>{
				nameof(Basis.Shims.BasisJiggleEventShim.Rebind),
				nameof(Basis.Shims.BasisJiggleEventShim.GetJiggleRigCount),
				nameof(Basis.Shims.BasisJiggleEventShim.GetJiggleRigName),
				nameof(Basis.Shims.BasisJiggleEventShim.FindJiggleRig),
				} },
			{ typeof(Basis.Shims.BasisContactEventShim), new HashSet<string>{
				nameof(Basis.Shims.BasisContactEventShim.Rebind),
				nameof(Basis.Shims.BasisContactEventShim.GetReceiverCount),
				nameof(Basis.Shims.BasisContactEventShim.FindReceiver),
				nameof(Basis.Shims.BasisContactEventShim.GetValue),
				nameof(Basis.Shims.BasisContactEventShim.IsTouched),
				nameof(Basis.Shims.BasisContactEventShim.GetTouchingPlayer),
				} },
			// Local permission changes. Same shape as the jiggle events above: fetching the
			// component is the opt-in, Rebind is only for proxies that appear late, and the
			// callback is resolved by name off the script.
			{ typeof(Basis.Shims.BasisPermissionEventShim), new HashSet<string>{
				nameof(Basis.Shims.BasisPermissionEventShim.Rebind),
				} },
			// Graphics settings changes. Same shape as the permission events above: fetching the
			// component is the opt-in, Rebind is only for proxies that appear late, and the
			// callback is resolved by name off the script.
			{ typeof(Basis.Shims.BasisGraphicsSettingsEventShim), new HashSet<string>{
				nameof(Basis.Shims.BasisGraphicsSettingsEventShim.Rebind),
				} },
			{ typeof(Basis.Shims.BasisPlatformEventShim), new HashSet<string>{
				nameof(Basis.Shims.BasisPlatformEventShim.Rebind),
				} },
			{ typeof(Basis.Shims.BasisLanguageEventShim), new HashSet<string>{
				nameof(Basis.Shims.BasisLanguageEventShim.Rebind),
				} },
			{ typeof(UnityEngine.GameObject), new HashSet<string>{
				typeof(GameObject).GetProperty(nameof(GameObject.transform)).GetGetMethod().Name,
				typeof(GameObject).GetProperty(nameof(GameObject.activeSelf)).GetGetMethod().Name,
				typeof(GameObject).GetProperty(nameof(GameObject.activeInHierarchy)).GetGetMethod().Name,
				typeof(GameObject).GetProperty(nameof(GameObject.layer)).GetGetMethod().Name,
				// The hierarchy walk is already reachable as this.GetComponentInChildren<T>() (declaring
				// type Component, unrestricted); without these the gameObject.* spelling silently failed.
				// Matches the scene box, which has granted them all along.
				nameof(GameObject.GetComponentInChildren),
				nameof(GameObject.GetComponentsInChildren),
				nameof(GameObject.GetComponentInParent),
				nameof(GameObject.GetComponentsInParent),
				nameof(GameObject.GetComponents),
				} },
			{ typeof(UnityEngine.LayerMask), new HashSet<string>{
				".ctor",
				"get_value",
				"op_Implicit",
				} },
			{ typeof(Basis.Shims.BasisPlayspaceInputShim), new HashSet<string>{
				nameof(Basis.Shims.BasisPlayspaceInputShim.SetLocomotion),
				nameof(Basis.Shims.BasisPlayspaceInputShim.SetHand),
				nameof(Basis.Shims.BasisPlayspaceInputShim.SetVerticalDelta),
				nameof(Basis.Shims.BasisPlayspaceInputShim.SetHorizontal),
				nameof(Basis.Shims.BasisPlayspaceInputShim.SetScale),
				nameof(Basis.Shims.BasisPlayspaceInputShim.Clear),
				} },
		};

		protected override HashSet<string> ExtraWhiteListType => extraWhiteListType;
		protected override HashSet<string> ExtraWhiteListFields => extraWhiteListFields;
		protected override Dictionary<Type, HashSet<string>> ExtraMethodWhitelist => extraMethodWhitelist;

		[NoAutoStaticsCleanup] static readonly HashSet<string> mergedWhiteListType = MergeTypes(extraWhiteListType);
		public static HashSet<string> GetWhiteListTypes() => mergedWhiteListType;

		protected override bool ExtraGetTypeOverride(string sType, out Type t)
		{
			switch (sType)
			{
				case "Basis.BasisNetworkBehaviour":
					// Generic network behaviours authored on avatars still use the avatar
					// transport so BasisNetworkPlayer assigns a stable MessageIndex.
					t = typeof(Basis.Shims.BasisNetworkAvatarCilboxBehaviour);
					return true;
				case "Basis.Scripts.Networking.Behaviour.BasisNetworkAvatarBehaviour":
					t = typeof(Basis.Shims.BasisNetworkAvatarCilboxBehaviour);
					return true;
				case "Basis.Scripts.BasisSdk.BasisAvatar":
					t = typeof(Basis.Shims.BasisAvatarShim);
					return true;
				case "Basis.Scripts.BasisSdk.BasisAvatar+OnReady":
					t = typeof(Basis.Shims.BasisAvatarShim.OnReady);
					return true;
				default:
					t = null;
					return false;
			}
		}
	}
}
