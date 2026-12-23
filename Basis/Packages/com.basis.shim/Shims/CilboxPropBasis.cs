using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using System.Collections.Generic;
using System;
using System.Reflection;

namespace Cilbox
{
	[AutoStaticsCleanup]
	[CilboxTarget]
	public partial class CilboxPropBasis : CilboxBasisCommon
	{
		static readonly HashSet<string> extraWhiteListType = new HashSet<string>(){
			// Prop-specific Basis types
			"Basis.Shims.*",
			"UnityEngine.InputSystem.Key", // BasisInputRequest.AddKey parameter enum.
			"Basis.BasisImageDownloader",
			"Basis.IBasisImageDownload",
			"Basis.BasisStringDownloader",
			"Basis.BasisUrl",
			// Basis media-player components. Playback control, status and events are open to a
			// prop; every route that opens a URL is blocked in CheckMethodAllowed until the player
			// itself asks the user before opening one.
			"BasisMediaPlayer",
			"BmState",
			"BmLiveness",
			"BasisMediaPlayerAudio",
			"BasisMediaPlayerStreaming",
			"BasisVideoMaterialOutput",
			"BasisVideoMaterialOutput+MaterialTarget",
			"BasisVideoTextureOutput",
			"BasisVideoProjectionMode",
			"BasisVideoStereoEye",
			"BasisVideoAspectMode",
			"BasisVideoPicture",
			"Basis.IBasisStringDownload",
            "Basis.Scripts.Networking.NetworkedAvatar.BasisNetworkPlayer",
            "Basis.Scripts.Networking.BasisNetworkPlayers", // Restrictive, see method whitelist (TryGetPlayerByUUID only).
            "Basis.Scripts.BasisSdk.BasisAvatar",           // Restrictive, see method whitelist (empty) + Animator field only.
            "Basis.Scripts.Drivers.BasisLocalAvatarDriver", // Restrictive, see method whitelist (empty) + HeadScale field only.
            "BasisPickupSyncNetworking",                    // Concrete runtime type of the pickup's BasisNetworkBehaviour field; held only, methods blocked (see below).
			"Basis.Scripts.Drivers.BasisLocalCameraDriver", // read-only static CameraInstance (field below)
			// Example-package button (com.basis.examples). Restrictive, see method whitelist below:
			// only set_ButtonDown is reachable, so a prop can wire a handler but not read the current
			// one, trigger ButtonUp, or call TriggerButtonDown()/TriggerButtonUp() directly.
			"Basis.Scripts.BasisSdk.Interactions.BasisInteractableButton",
			// ButtonDown/ButtonUp's delegate type. Needed to construct/assign a handler; the delegate's
			// own Invoke is unreachable regardless (CheckMethodAllowed blanket-denies any "Invoke" method).
			"Basis.Scripts.BasisSdk.Interactions.BasisInteractableButton+ClickEvent",
			"Basis.Scripts.BasisSdk.Players.BasisTeleportMode",

			// System IO
			"System.IO.BinaryReader",
			"System.IO.BinaryWriter",
			"System.IO.MemoryStream",
			"System.IO.Stream",
			"System.IO.SeekOrigin",

			// Unity types - rendering / mesh extras
			"UnityEngine.Graphics",
			"UnityEngine.Rendering.AsyncGPUReadback",
			"UnityEngine.Rendering.AsyncGPUReadbackRequest",
			"Unity.Collections.NativeArray*",

			// Unity types - lighting
			"UnityEngine.Light",
			"UnityEngine.LightShadowCasterMode",
			"UnityEngine.LightShadows",
			"UnityEngine.LightType",
			"UnityEngine.LightRenderMode",
			"UnityEngine.LightProbeProxyVolume",
			"UnityEngine.ShadowQuality",
			"UnityEngine.ShadowResolution",
			"UnityEngine.ShadowProjection",
			"UnityEngine.ShadowmaskMode",

			// Unity types - camera
			"UnityEngine.Camera",
			"UnityEngine.Camera+MonoOrStereoscopicEye",
			"UnityEngine.Camera+StereoscopicEye",

			// Unity types - physics
			"UnityEngine.BoxCollider",
			"UnityEngine.CapsuleCollider",
			"UnityEngine.CharacterController",
			"UnityEngine.Collider",
			"UnityEngine.Collision",
			"UnityEngine.CollisionDetectionMode",
			"UnityEngine.ConfigurableJoint",
			"UnityEngine.ContactPoint",
			"UnityEngine.FixedJoint",
			"UnityEngine.ForceMode",
			"UnityEngine.HingeJoint",
			"UnityEngine.Joint",
			"UnityEngine.JointAngleLimits2D",
			"UnityEngine.JointDrive",
			"UnityEngine.JointLimits",
			"UnityEngine.JointMotor",
			"UnityEngine.JointProjectionMode",
			"UnityEngine.JointSpring",
			"UnityEngine.MeshCollider",
			"UnityEngine.MeshColliderCookingOptions",
			"UnityEngine.PhysicMaterial",
			"UnityEngine.PhysicMaterialCombine",
			"UnityEngine.Physics",
			"UnityEngine.QueryTriggerInteraction",
			"UnityEngine.Rigidbody",
			"UnityEngine.RigidbodyConstraints",
			"UnityEngine.RigidbodyInterpolation",
			"UnityEngine.SphereCollider",
			"UnityEngine.SoftJointLimit",
			"UnityEngine.SoftJointLimitSpring",
			"UnityEngine.SpringJoint",

			// Unity types - particles
			"UnityEngine.ParticleSystem",
			"UnityEngine.ParticleSystem+*",
			"UnityEngine.ParticleSystemRenderer",
			"UnityEngine.ParticleSystemSimulationSpace",
			"UnityEngine.ParticleSystemShapeType",
			"UnityEngine.ParticleSystemSortMode",
			"UnityEngine.ParticleSystemRenderMode",
			"UnityEngine.ParticleSystemStopBehavior",
			"UnityEngine.ParticleSystemEmissionType",
		};

		static readonly HashSet<string> extraWhiteListFields = new HashSet<string>(){
			// Unity physics struct fields
			"UnityEngine.ContactPoint.*",
			"UnityEngine.JointAngleLimits2D.*",
			"UnityEngine.JointDrive.*",
			"UnityEngine.JointLimits.*",
			"UnityEngine.JointMotor.*",
			"UnityEngine.JointSpring.*",
			"UnityEngine.SoftJointLimit.*",
			"UnityEngine.SoftJointLimitSpring.*",
			"BasisNetworkContentBase+BasisContentInformation.*",
			// Read-only access to the avatar's Animator so mirror scripts can clone the humanoid root.
			"Basis.Scripts.BasisSdk.BasisAvatar.Animator",
			// Read-only local head scale (Vector3) so cloned mirror heads match the local player.
			"Basis.Scripts.Drivers.BasisLocalAvatarDriver.HeadScale",
			"Basis.Scripts.Drivers.BasisLocalCameraDriver.CameraInstance",
			// Playback tuning is safe to read/write from a prop. The URL fields are withheld
			// because the session governor and the networking component reopen and share
			// whatever they hold; allowLocalAddresses, the engine capture fields and the static
			// engine defaults are withheld because they reach the local network, the disk, or
			// every player in the scene; StopOnDisable is withheld because off lets a hidden
			// prop keep decoding.
			"BasisMediaPlayer.playOnStart",
			"BasisMediaPlayer.liveness",
			"BasisMediaPlayer.maxDivergenceMs",
			"BasisMediaPlayer.BufferDepthOverrideMs",
			"BasisMediaPlayer.DisplayName",
			"BasisMediaPlayer.AutoPlayOnSourceAssigned",
			"BasisMediaPlayer.Loop",
			"BasisMediaPlayer.LoopRestartDelaySeconds",
			"BasisMediaPlayer.StopAfterSeconds",
			"BasisMediaPlayer.Volume",
			"BasisMediaPlayer.Mute",
			"BasisMediaPlayer.VerboseLogging",
			"BasisMediaPlayerAudio.*",
			// Streaming URLs/platform selection are script-configurable, but ConfigureOnStart
			// is intentionally withheld so Cilbox cannot re-enable content auto-start.
			"BasisMediaPlayerStreaming.StreamUrl",
			"BasisMediaPlayerStreaming.AutoSelectPerPlatform",
			"BasisMediaPlayerStreaming.PcUrl",
			"BasisMediaPlayerStreaming.QuestUrl",
			"BasisVideoMaterialOutput.*",
			"BasisVideoTextureOutput.*",
		};

		static readonly Dictionary<Type, HashSet<string>> extraMethodWhitelist = new Dictionary<Type, HashSet<string>>()
		{
			{ typeof(UnityEngine.GameObject), new HashSet<string>{
				typeof(GameObject).GetProperty(nameof(GameObject.transform)).GetGetMethod().Name,
				typeof(GameObject).GetProperty(nameof(GameObject.activeSelf)).GetGetMethod().Name,
				typeof(GameObject).GetProperty(nameof(GameObject.activeInHierarchy)).GetGetMethod().Name,
				typeof(GameObject).GetProperty(nameof(GameObject.layer)).GetGetMethod().Name,
				} },
			{ typeof(UnityEngine.Graphics), new HashSet<string>{ "Blit" } },
			// Scripted player locomotion is an AVATAR-box feature; Basis.Shims.* is type-whitelisted here, so
			// block every method to keep prop scripts out of the local player's locomotion. Reading input
			// (BasisInputShim, BasisLocalInputShim) reads the local player on every client, whoever spawned the
			// prop. The desktop and controller shims stay world only.
			{ typeof(Basis.Shims.BasisPlayspaceInputShim), new HashSet<string>() },
			{ typeof(Basis.Shims.BasisDesktopInputShim), new HashSet<string>() },
			{ typeof(Basis.Shims.BasisControllerInputShim), new HashSet<string>() },
			{ typeof(Basis.Shims.BasisRemotePlayerAudioShim), new HashSet<string>() },
			{ typeof(Basis.Shims.BasisSpawnShim), new HashSet<string>() },
			{ typeof(Basis.Shims.BasisSceneShim), new HashSet<string>() },
			// Props may ask whether the local player sits; the seat itself is a world object.
			{ typeof(Basis.Shims.BasisSeatShim), new HashSet<string>{ $"get_{nameof(Basis.Shims.BasisSeatShim.IsSeated)}" } },
			{ typeof(Basis.Shims.BasisVelocityShim), new HashSet<string>{ $"get_{nameof(Basis.Shims.BasisVelocityShim.Velocity)}" } },
			{ typeof(Basis.Shims.BasisWeatherShim), new HashSet<string>{ $"get_{nameof(Basis.Shims.BasisWeatherShim.WindSpeed)}", $"get_{nameof(Basis.Shims.BasisWeatherShim.WindDirection)}", $"get_{nameof(Basis.Shims.BasisWeatherShim.Gust)}", $"get_{nameof(Basis.Shims.BasisWeatherShim.Rain)}", nameof(Basis.Shims.BasisWeatherShim.GetPlayerWindSpeed), nameof(Basis.Shims.BasisWeatherShim.GetPlayerWindDirection), nameof(Basis.Shims.BasisWeatherShim.GetPlayerGust), nameof(Basis.Shims.BasisWeatherShim.GetPlayerRain) } },
			// Jiggle grab/touch events, so a prop with jiggle can answer being handled the same way
			// an avatar or a world object can.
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
			{ typeof(Basis.Shims.BasisExternalLinkShim), new HashSet<string>{
				nameof(Basis.Shims.BasisExternalLinkShim.Open),
				nameof(Basis.Shims.BasisExternalLinkShim.IsValidUrl),
				} },
			{ typeof(UnityEngine.Rendering.AsyncGPUReadback), new HashSet<string>{ "Request" } },
			{ typeof(BitConverter), new HashSet<string>{
				"GetBytes", "ToBoolean", "ToChar", "ToDouble", "ToInt16", "ToInt32",
				"ToInt64", "ToSingle", "ToString", "ToUInt16", "ToUInt32", "ToUInt64",
				"DoubleToInt64Bits", "Int64BitsToDouble", "SingleToInt32Bits", "Int32BitsToSingle" } },
			{ typeof(Convert), new HashSet<string>{
				"ToInt16", "ToInt32", "ToInt64", "ToUInt16", "ToUInt32", "ToUInt64",
				"ToByte", "ToSByte", "ToBoolean", "ToChar", "ToSingle", "ToDouble",
				"ToString", "ToBase64String", "FromBase64String",
				"ToDateTime", "ToDecimal" } },
			{ typeof(UnityEngine.Camera), new HashSet<string>{
				"GetStereoNonJitteredProjectionMatrix",
				"GetStereoProjectionMatrix",
				"GetStereoViewMatrix",
				"ScreenPointToRay",
				"ScreenToViewportPoint",
				"ScreenToWorldPoint",
				"ViewportPointToRay",
				"ViewportToScreenPoint",
				"ViewportToWorldPoint",
				"WorldToScreenPoint",
				"WorldToViewportPoint",
				"get_aspect",
				"get_cameraToWorldMatrix",
				"get_cullingMask",
				"get_farClipPlane",
				"get_fieldOfView",
				"get_main",
				"get_nearClipPlane",
				"get_orthographic",
				"get_orthographicSize",
				"get_pixelHeight",
				"get_pixelWidth",
				"get_projectionMatrix",
				"get_stereoActiveEye",
				"get_stereoConvergence",
				"get_stereoEnabled",
				"get_stereoSeparation",
				"get_worldToCameraMatrix",
				} },
			{ typeof(UnityEngine.Physics), new HashSet<string>{
				"BoxCast", "BoxCastAll", "BoxCastNonAlloc",
				"CapsuleCast", "CapsuleCastAll", "CapsuleCastNonAlloc",
				"CheckBox", "CheckCapsule", "CheckSphere",
				"ClosestPoint",
				"ComputePenetration",
				"GetIgnoreLayerCollision",
				"Linecast",
				"OverlapBox", "OverlapBoxNonAlloc",
				"OverlapCapsule", "OverlapCapsuleNonAlloc",
				"OverlapSphere", "OverlapSphereNonAlloc",
				"Raycast", "RaycastAll", "RaycastNonAlloc",
				"SphereCast", "SphereCastAll", "SphereCastNonAlloc",
				"get_autoSimulation", "get_autoSyncTransforms", "get_gravity",
				"get_queriesHitBackfaces", "get_queriesHitTriggers",
				"get_sleepThreshold", "get_defaultContactOffset",
				} },
			{
				typeof(BasisNetworkContentBase),
				new HashSet<string>
				{
					"TryGetIdentifier",
					"get_CreatorUUID",
				}
			},
			// The prop box can already correlate a UUID to a player through TryGetPlayerByUUID,
			// so handing it the creator string directly grants nothing new.
			{
				typeof(BasisContent),
				new HashSet<string>
				{
					"CreatorUUID",
				}
			},
            {
				typeof(Basis.Scripts.Networking.BasisNetworkPlayers),
				new HashSet<string>
				{
					"TryGetPlayerByUUID",
				}
			},
			{
				typeof(Basis.Scripts.Networking.NetworkedAvatar.BasisNetworkPlayer),
				new HashSet<string>
				{
					"get_IsLocal",
					"TryGetPlayer",
				}
			},
            {
				typeof(Basis.Scripts.BasisSdk.Players.IBasisPlayer),
				new HashSet<string>
				{
					"get_BasisAvatar",
					"get_IsLocal",
				}
			},
			// BasisAvatar: block every method; only the Animator field is reachable (field whitelist above).
			{
				typeof(Basis.Scripts.BasisSdk.BasisAvatar),
				new HashSet<string>()
			},
			// BasisLocalAvatarDriver: block every method; only the static HeadScale field is reachable (field whitelist above).
			{
				typeof(Basis.Scripts.Drivers.BasisLocalAvatarDriver),
				new HashSet<string>()
			},
			// BasisLocalCameraDriver: world-space stereo eye reads only (copied Vector3), plus the static CameraInstance field (whitelisted above); everything else blocked.
			{
				typeof(Basis.Scripts.Drivers.BasisLocalCameraDriver),
				new HashSet<string>
				{
					nameof(Basis.Scripts.Drivers.BasisLocalCameraDriver.LeftEyeWorldPosition),
					nameof(Basis.Scripts.Drivers.BasisLocalCameraDriver.RightEyeWorldPosition),
				}
			},
			// BasisPickupSyncNetworking: type-whitelisted only so the pickupNet reference survives the
			// contraband check; block every direct method. Legitimate calls (TryGetIdentifier) resolve
			// through the base BasisNetworkContentBase / BasisNetworkBehaviour whitelist instead.
			{
				typeof(global::BasisPickupSyncNetworking),
				new HashSet<string>()
			},
#if BASIS_HAS_EXAMPLES
			// BasisInteractableButton: only the setter a prop needs to wire its own "pressed" handler.
			// ButtonUp, both getters and TriggerButtonDown/Up are withheld until a script actually
			// needs them - get_ButtonDown/Up would hand back another script's live delegate.
			// Lives in com.basis.examples, which headless builds strip; the string whitelist entries
			// above stay unconditional and are simply unmatchable when the package is absent.
			{
				typeof(Basis.Scripts.BasisSdk.Interactions.BasisInteractableButton),
				new HashSet<string>
				{
					"set_ButtonDown",
				}
			},
#endif
		};

		protected override HashSet<string> ExtraWhiteListType => extraWhiteListType;
		protected override HashSet<string> ExtraWhiteListFields => extraWhiteListFields;
		protected override Dictionary<Type, HashSet<string>> ExtraMethodWhitelist => extraMethodWhitelist;

		public override bool CheckMethodAllowed(out MethodInfo mi, Type declaringType, string name,
			SerializedTypeDescriptor[] parametersIn, SerializedTypeDescriptor[] genericArgumentsIn, string fullSignature)
		{
#if BASIS_HAS_MEDIAPLAYER
			if (declaringType == typeof(global::BasisMediaPlayer))
			{
				// A prop opens URLs only through routes that ask the user first (Open,
				// LoadUrl, and Configure on BasisMediaPlayerStreaming). OpenResolved
				// takes what a resolver produced on trust, so a prop could hand it a forged
				// result and skip the prompt; sidecar subtitles are fetched from a URL the
				// caller picks with no prompt at all. LoadLocalPath and LoadSource can reach
				// the viewer's own files, which a prop has no business opening even with
				// consent. CaptureScreenshot writes to the viewer's disk. Play, pause,
				// seek, stop, track selection, status and events stay available.
				if (FlooredMember(declaringType, name))
				{
					mi = null;
					return Beyond(MethodItem(declaringType, name), true);
				}
				if ((name == nameof(global::BasisMediaPlayer.OpenResolved) ||
					name == nameof(global::BasisMediaPlayer.SetSubtitleTracks)) &&
					!Beyond(MethodItem(declaringType, name), false))
				{
					mi = null;
					return false;
				}
				if (!IsPublicMethod(declaringType, name, parametersIn, genericArgumentsIn, fullSignature) &&
					!Beyond(MethodItem(declaringType, name), true))
				{
					mi = null;
					return false;
				}
			}
#endif

			return base.CheckMethodAllowed(out mi, declaringType, name, parametersIn, genericArgumentsIn, fullSignature);
		}

		[NoAutoStaticsCleanup] static readonly HashSet<string> mergedWhiteListType = MergeTypes(extraWhiteListType);
		public static HashSet<string> GetWhiteListTypes() => mergedWhiteListType;
	}
}
