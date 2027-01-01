using Basis.BasisUI;
using Basis.Scripts.Common;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.Drivers;
using Basis.Scripts.TransformBinders.BoneControl;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using System.Collections;
using Basis.Scripts.BasisSdk.Highlight;
using Basis.Scripts.BasisSdk.Players;
using Unity.Mathematics;

namespace Basis.Scripts.BasisSdk.Interactions
{
    /// <summary>
    /// Interactable that supports being picked up, hovered, and manipulated by input sources
    /// (hands or desktop center-eye). Handles highlight mesh creation, input-state transitions,
    /// constraint-based following, desktop zoom/rotate ("zoop") behavior, and realistic drop velocities.
    /// </summary>
    public class BasisPickupInteractable : BasisInteractableObject
    {
        #region Inspector: Pickup Settings

        /// <summary>
        /// When <see langword="true"/>, sets the attached <see cref="Rigidbody"/> to <see cref="Rigidbody.isKinematic"/>
        /// while interacting to avoid physics jitter. If <see langword="false"/>, gravity is disabled during interaction instead.
        /// </summary>
        [Header("Pickup Settings")]
        public bool KinematicWhileInteracting = true;

        /// <summary>
        /// Allows the same player/input to steal interaction from itself, enabling quick re-grabs.
        /// </summary>
        [Tooltip("Enables the ability to self-steal")]
        public bool CanSelfSteal = true;

        /// <summary>
        /// If <see langword="true"/>, the object will smoothly interpolate to the hand position/rotation on pickup.
        /// </summary>
        [Tooltip("The object will move to the player's hand instead of keeping its offset on pickup")]
        public bool LerpToHandOnPickup = true;

        /// <summary>
        /// VR only: while a hand holds the object, follow the avatar's final IK-solved hand bone instead of the
        /// pre-IK hand target, so the object stays welded to the rendered hand and does not slide in the grip.
        /// </summary>
        [Tooltip("VR: weld the held object to the avatar's final IK-solved hand so it doesn't slide in the grip")]
        public bool WeldToHand = true;

        /// <summary>
        /// Brings the nearest edge to the hand on pickup even though the colliders are triggers. For cards whose
        /// only collider is their grab volume.
        /// </summary>
        [System.NonSerialized] public bool SeatByTriggerColliders;

        /// <summary>
        /// Optional authored grip: the transform on this object that should coincide with the player's hand while
        /// it is held. When set, a welded hand grab seats the object so this transform lands on the palm with the
        /// hand's orientation — the only way an object can arrive the right way up, since without it a grab can
        /// pull the nearest collider surface in but has nothing to say about which way the object should point.
        /// Ignored for desktop holds, whose follow frame is the view rather than a hand.
        /// </summary>
        [Tooltip("Optional: child transform that should sit in the hand when held. Empty = seat the nearest collider surface and keep the object's current angle.")]
        public Transform GripPoint;

        [Tooltip("VR: how the holding hand's fingers are posed. None leaves them on tracking, Fixed Location holds Fixed Finger Pose, Automatic closes them onto the object's colliders")]
        public BasisPickupFingerPose FingerPose = BasisPickupFingerPose.None;
        [Tooltip("Fixed Location: curl (x, -1 closed to 1 open) and splay (y) per finger, thumb to little, mirrored for the left hand")]
        public Vector2[] FixedFingerPose = { new Vector2(-0.5f, 0f), new Vector2(-0.5f, 0f), new Vector2(-0.5f, 0f), new Vector2(-0.5f, 0f), new Vector2(-0.5f, 0f) };

        /// <summary>
        /// Show Highlight on haver. does not effect on hover exit.
        /// </summary>
        public bool ShowHighlightOnHover = true;
        /// <summary>
        /// Desktop-only rotation speed multiplier when dragging to rotate the held object.
        /// </summary>
        public float DesktopRotateSpeed = 0.1f;

        /// <summary>
        /// Desktop-only zoom step in Unity units per mouse wheel tick.
        /// </summary>
        [Tooltip("Unity units per scroll step. In VR the thumbstick moves an object held at a distance by the same setting. 0 turns both off, for an object that a script elsewhere in the world steers with the stick")]
        public float DesktopZoopSpeed = 0.2f;

        /// <summary>
        /// Minimum distance from the source during desktop zoom.
        /// </summary>
        public float DesktopZoopMinDistance = 0.2f;

        /// <summary>
        /// Maximum distance from the source during desktop zoom (additional reach applied based on player height).
        /// </summary>
        public float DesktopZoopMaxDistance = 2.0f;

        /// <summary>
        /// If <see langword="true"/>, builds a simple mesh at <see cref="Start"/> to visualize/highlight the collider
        /// id there are no MeshRenderer children of this GameObject.
        /// </summary>
        [Tooltip("Generate a mesh on start to approximate the referenced collider")]
        public bool GenerateColliderMesh = true;

        /// <summary>
        /// Minimum linear velocity threshold used when applying release velocity on drop.
        /// </summary>
        [Space(10)]
        public float minLinearVelocity = 0.5f;

        /// <summary>
        /// Multiplier applied to linear velocity when interaction ends.
        /// </summary>
        public float interactEndLinearVelocityMultiplier = 1.0f;

        /// <summary>
        /// Minimum angular velocity threshold used when applying release velocity on drop.
        /// </summary>
        [Space(5)]
        public float minAngularVelocity = 0.5f;

        /// <summary>
        /// Multiplier applied to angular velocity when interaction ends.
        /// </summary>
        public float interactEndAngularVelocityMultiplier = 1.0f;

        /// <summary>
        /// Length of the motion window averaged into the release velocity. Longer smooths tracking noise,
        /// shorter preserves sharp flicks.
        /// </summary>
        [Space(5)]
        public float throwWindowSeconds = 0.05f;

        /// <summary>
        /// How far back from the release frame the throw estimate may place its window, covering the delay
        /// between the peak of the swing and the release input registering.
        /// </summary>
        public float throwLookbackSeconds = 0.15f;
        #endregion

        #region Inspector: References

        [Header("References")]
        /// <summary>
        /// Optional rigidbody reference for physics-based motion and release velocities.
        /// </summary>
        public Rigidbody RigidRef;

        /// <summary>
        /// Parent constraint that drives the object to follow the active input source with offsets.
        /// </summary>
        [SerializeReference]
        protected internal BasisParentConstraint InputConstraint;

        #endregion

        #region Runtime/Internal State

        /// <summary>
        /// Highlight mesh instance cloned from <see cref="ColliderRef"/> (if enabled).
        /// </summary>
        protected internal GameObject HighlightClone;

        /// <summary>
        /// Renderers to highlight when this object is hovered (if enabled).
        /// It's populated from any mesh or skinned mesh renderers on the object, or <see cref="ColliderRef"/> no renderers are found.
        /// </summary>
        internal Renderer[] HighlightRenderers;

        /// <summary>
        /// Source collider each generated <see cref="HighlightClone"/> renderer was built from,
        /// index-matched to <see cref="HighlightRenderers"/>. Null when the highlight uses the
        /// object's own renderers instead of generated collider meshes.
        /// </summary>
        private Collider[] _highlightCloneSources;

        /// <summary>
        /// Stores the previous kinematic state when toggling during interaction.
        /// </summary>
        public bool _previousKinematicValue = true;

        /// <summary>
        /// Stores the previous gravity state when toggling during interaction.
        /// </summary>
        internal bool _previousGravityValue = true;

        /// <summary>
        /// Addressable key for the highlight material.
        /// </summary>
        public const string k_LoadMaterialAddress = "Interactable/InteractHighlightMat.mat";

        /// <summary>
        /// Name assigned to the generated collider highlight clone.
        /// </summary>
        public const string k_CloneName = "HighlightClone";

        /// <summary>
        /// Smoothing time for desktop zoom interpolation.
        /// </summary>
        public const float k_DesktopZoopSmoothing = 0.2f;

        /// <summary>
        /// Maximum speed for desktop zoom interpolation.
        /// </summary>
        public const float k_DesktopZoopMaxVelocity = 10f;

        /// <summary>
        /// Desktop Shift + mouse wheel scaling: wheel steps needed to cross the whole
        /// <see cref="minScalePercent"/> to <see cref="maxScalePercent"/> range.
        /// </summary>
        public const float k_DesktopScaleStepsAcrossRange = 20f;

        /// <summary>
        /// Lock context used to temporarily pause head/camera updates while rotating in desktop.
        /// </summary>
        private readonly BasisLocks.LockContext HeadLock = BasisLocks.GetContext(BasisLocks.LookRotation);

        private string headPauseRequestName;

        private bool pauseHead = false;
        private Vector3 targetOffset = Vector3.zero;
        private Vector3 currentZoopVelocity = Vector3.zero;

        /// <summary>
        /// Event-like callback invoked every frame a trigger state is detected while interacting.
        /// </summary>
        public UnityEngine.Events.UnityEvent<BasisPickUpUseMode> OnPickupUse;

        /// <summary>
        /// Optional hook points that must all return <see langword="true"/> for hover to be allowed.
        /// </summary>
        public List<Func<BasisInput, bool>> CanHoverInjected = new();

        /// <summary>
        /// Optional hook points that must all return <see langword="true"/> for interaction to be allowed.
        /// </summary>
        public List<Func<BasisInput, bool>> CanInteractInjected = new();

        private struct BasisThrowSample
        {
            public Vector3 Linear;
            public Vector3 Angular;
            public float Delta;
        }

        private const int k_ThrowSampleCapacity = 16;
        private readonly BasisThrowSample[] _throwSamples = new BasisThrowSample[k_ThrowSampleCapacity];
        private int _throwSampleCount;
        private int _throwSampleHead;
        private Vector3 _previousPosition;
        private Quaternion _previousRotation;

        #endregion

        #region Scale With Gesture
        [Header("Scale With Gesture")]
        /// <summary>
        /// When <see langword="true"/>, enables scaling the object by moving both hands apart/together while holding it.
        /// </summary>
        public bool enableScaleWithGesture = false;
        /// <summary>
        /// Minimum percentage the object can be ensmallened to.
        /// </summary>
        public float minScalePercent = 50f;
        /// <summary>
        /// Maximum percentage the object can be embiggened to.
        /// </summary>
        public float maxScalePercent = 200f;

        /// <summary>
        /// Uniform scale that <see cref="minScalePercent"/> and <see cref="maxScalePercent"/> are measured
        /// against. Defaults to the scale captured in <see cref="Start"/>; objects whose scale is driven at
        /// runtime override this so the range tracks their live size instead of an authored value.
        /// </summary>
        protected virtual float GestureScaleReference => _scaleAtStart.x;

        /// <summary>
        /// Applies a single gesture scale step. Objects that do not own their <see cref="Transform.localScale"/>
        /// outright override this to route the step through their own sizing.
        /// </summary>
        protected virtual void ApplyGestureScaleStep(BasisTransform.Direction scaleDirection, float stepSize, float minScale, float maxScale)
        {
            BasisTransform.ScaleObjectBetween(transform, scaleDirection, stepSize, minScale, maxScale);
        }
        #endregion

        #region Lock to Axis

        [Header("Lock to Axis")]
        /// <summary>
        /// When set to an axis, constrains movement to that axis only. Ideal for sliders and buttons.
        /// </summary>
        public BasisAxisType constrainToAxis = BasisAxisType.None;
        /// <summary>
        /// Maximum positive travel limit from the starting position along the constrained axis, in meters.
        /// </summary>
        public float positiveTravelLimit = 0.2f;
        /// <summary>
        /// Maximum negative travel limit from the starting position along the constrained axis, in meters.
        /// </summary>
        public float negativeTravelLimit = 0.0f;

        # endregion

        #region Lock to Hinge

        [Header("Lock to Hinge")]
        [Tooltip("When set to an axis, the held object only turns around that local axis through its own origin, like a door or hatch. Put the origin on the hinge. Overrides Lock to Axis.")]
        public BasisAxisType hingeAxis = BasisAxisType.None;
        [Tooltip("Lowest signed angle the hinge turns to from its starting rotation, in degrees. Use a negative value to open the other way.")]
        public float hingeMinAngle = 0f;
        [Tooltip("Highest signed angle the hinge turns to from its starting rotation, in degrees. This is the opening angle.")]
        public float hingeMaxAngle = 90f;

        private float _hingeHandAngle;

        #endregion

        #region Grid Snap & Rotation Lock

        [Header("Grid Snap & Rotation Lock")]
        [Tooltip("Snaps the held object's world position to a grid while held.")]
        public bool enableGridSnap = false;
        [Tooltip("Grid cell size in meters used when grid snapping.")]
        public float gridSnapSize = 0.25f;
        [Tooltip("Snaps the held object's rotation to fixed angular increments while held.")]
        public bool enableRotationSnap = false;
        [Tooltip("Rotation increment in degrees used when rotation snapping.")]
        public float rotationSnapDegrees = 15f;

        #endregion

        # region Auto Return
        [Header("Auto Return")]
        [Tooltip("Target world position to move to.")]
        /// <summary>
        /// When <see langword="true"/>, object will return to its starting position, scale and rotation after being released for a duration of time
        /// </summary>
        public bool enableAutoReturn = false;
        Vector3 _positionAtStart;
        bool _travelOriginSet;
        Quaternion _rotationAtStart;
        Vector3 _scaleAtStart;

        /// <summary>
        /// Amount of time between when an object is released and when it begins to transform back to original state, in seconds
        /// </summary>
        [Tooltip("Delay in seconds before moving.")]
        public float delay = 3f;

        /// <summary>
        /// Amount of time an object will take to transition back to original state after it begins, in seconds
        /// </summary>
        [Tooltip("If > 0, the object will interpolate to the target over this duration; if 0, it will jump instantly.")]
        public float duration = 0f;

        /// <summary>
        /// Type of easing to apply to the interpolation when moving back to original state
        /// </summary>
        [Tooltip("Easing preset to apply to the interpolation.")]
        public BasisEasing.EasingType easing = BasisEasing.EasingType.Linear;

        /// <summary>
        /// Custom AnimationCurve to use for easing instead of the preset options
        /// </summary>
        [Tooltip("Use a custom AnimationCurve instead of the preset easing.")]
        public bool useCustomCurve = false;

        [Tooltip("Custom easing curve evaluated over 0..1 (time).")]
        public AnimationCurve customCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);
        private Coroutine _autoReturnCoroutine;
        # endregion

        public bool CanSelfStealResolved => CanSelfSteal && !BasisDeviceManagement.IsUserInDesktop();

        private const float lerpToHandDuration = 0.05f;
        private const float FlightTimePerMetre = 0.045f;
        private const float FlightMaxDuration = 0.24f;
        private const float FlightSwingTimePerMetre = 0.09f;
        private const float FlightMaxSwingTime = 0.24f;
        private const float FlightNearDistance = 0.3f;
        private float _flightDuration = lerpToHandDuration;
        private bool _steeredFlight;
        private bool _justLanded;
        private Vector3 _flightSource;
        private Vector3 _flightAim;
        private BasisGrabCurve _flightCurve;
        private Vector3 _flightBend;
        private Vector3 _flightPlayerStart;
        private bool _comesToHand;
        private bool _away;
        private bool _stickPushed;
        private bool _stickIsScripts;
        private Vector3 _heldPoint;
        private Vector3 _heldAim;
        private Vector3 _heldLag;
        private BasisHeldSwing _swing;
        private int _swingFrame;
        private float _flightProgress;
        private bool _lerping;
        private bool _weldedHold;
        private bool _gripAlignedHold;
        private bool _fingerWrapPending, _fingerPoseApplied, _fingerPoseLeft;
        private BasisColliderGraspSurface fingerWrapColliders;
        private Vector3 _grabPoint;
        private Quaternion _grabSourceRotation = Quaternion.identity;

        /// <summary>
        /// True while this hold is actually driven by <see cref="GripPoint"/> — a welded hand hold whose
        /// grip solve succeeded, and past the pick-up ease so the object has arrived on it. The networked
        /// hold reads this before telling remotes to re-solve the grip from their own copy of the prefab:
        /// an authored GripPoint that the local hold never aligned to (weld off, a desktop grab, still
        /// easing in) would otherwise have every observer hold the object by a handle the owner is not.
        /// </summary>
        internal bool HoldIsGripAligned => _gripAlignedHold && !_lerping;

        protected internal virtual bool HoldControlsKinematic => KinematicWhileInteracting;

        protected internal virtual bool HoldFollowsHand => !IsMotionLocked;

        private bool LerpsToHand => LerpToHandOnPickup && hingeAxis == BasisAxisType.None;

        /// <summary>Whether it may trail the hand while it is held at a distance.</summary>
        protected virtual bool SwingsOnLine => HoldFollowsHand;

        /// <summary>False while something else than one hand's beam decides where it is.</summary>
        protected virtual bool CanBeHeldAway => true;

        internal bool IsMotionLocked => constrainToAxis != BasisAxisType.None || hingeAxis != BasisAxisType.None;

        internal void ClampToTravelLimits()
        {
            if (!_travelOriginSet) return;
            if (hingeAxis != BasisAxisType.None)
            {
                transform.SetLocalPositionAndRotation(_positionAtStart, HingeLocalRotation(ClampHingeAngle(CurrentHingeAngle())));
                return;
            }
            if (constrainToAxis == BasisAxisType.None) return;
            Vector3 p = transform.localPosition;
            float lo = -math.max(negativeTravelLimit, 0f), hi = math.max(positiveTravelLimit, 0f);
            switch (constrainToAxis)
            {
                case BasisAxisType.X: p.x = math.clamp(p.x, _positionAtStart.x + lo, _positionAtStart.x + hi); break;
                case BasisAxisType.Y: p.y = math.clamp(p.y, _positionAtStart.y + lo, _positionAtStart.y + hi); break;
                case BasisAxisType.Z: p.z = math.clamp(p.z, _positionAtStart.z + lo, _positionAtStart.z + hi); break;
            }
            transform.localPosition = p;
        }

        private static readonly Vector3 magicNumberHandOffsetRight = new(0.26f, -0.14f, 0.24f); // right, down, forward
        private Quaternion magicNumberHandRotationRight = Quaternion.Euler(00, 010, -100);
        private static readonly Vector3 magicNumberHandOffsetLeft = new(-0.26f, -0.14f, 0.24f); // left, down, forward
        private Quaternion magicNumberHandRotationLeft = Quaternion.Euler(0, -10, -80);
        private Vector3 magicNumberItemDeltaRight = new(-.05f, .025f, .05f); // slightly inward from right hand
        private Vector3 magicNumberItemDeltaLeft = new(.05f, .025f, .05f);   // slightly inward from left hand

        private BasisLocalBoneControl useHandBoneControl;
        private Vector3 useMagicNumberHandOffset;
        private Quaternion useMagicNumberHandRotation;
        private Vector3 useMagicNumberItemDelta;

        private float _previousDistance = 0;

        private bool _pickupUseLastEffectiveState;
        private bool _pickupUsePendingRelease;
        /// <summary>
        /// Unity start hook. Ensures references, allocates constraint, loads highlight material, and optionally builds the collider highlight mesh.
        /// </summary>
        public void Start()
        {
            transform.GetLocalPositionAndRotation(out _positionAtStart, out _rotationAtStart);
            _travelOriginSet = true;
            _scaleAtStart = transform.localScale;

            if (RigidRef == null)
            {
                TryGetComponent(out RigidRef);
            }
            InputConstraint = new BasisParentConstraint();
            InputConstraint.sources = new BasisConstraintSourceData[] { new() { weight = 1f } };
            InputConstraint.Enabled = false;

            headPauseRequestName = $"{nameof(BasisPickupInteractable)}-{gameObject.GetEntityId()}";

            // NOTE: Collider mesh highlight position and size is only updated on Start().
            //       If runtime updates are required, handle them elsewhere or create a specialized interactable.
            CalculateHighlightRenderers();

            OnInteractStartEvent.AddListener(OnInteractionEventFired);
        }

        private void OnEnable()
        {
            BasisDeviceManagement.OnBootModeChanged += OnBootModeChanged;
        }

        private void OnDisable()
        {
            BasisDeviceManagement.OnBootModeChanged -= OnBootModeChanged;
            Drop();
        }

        private void OnBootModeChanged(string mode)
        {
            if (BasisLocalPlayer.Instance != null)
            {
                BasisLocalPlayer.Instance.OnLatePollData -= OverrideDesktopHandTarget;
            }

            Drop();
        }

        internal void OnInteractionEventFired(BasisInput input)
        {
            if (enableAutoReturn && _autoReturnCoroutine != null)
            {
                StopCoroutine(_autoReturnCoroutine);
                _autoReturnCoroutine = null;
            }
        }

        /// <summary>
        /// Toggles the visibility of the highlight clone, if present.
        /// </summary>
        /// <param name="highlight">Whether to enable the highlight.</param>
        public void HighlightObject(bool highlight)
        {
            // Left active afterwards so the outline can fade; its renderers are never enabled.
            if (HighlightClone != null && highlight)
            {
                HighlightClone.SetActive(true);
            }

            if (HighlightRenderers == null || HighlightRenderers.Length == 0)
            {
                return;
            }

            if (!highlight)
            {
                foreach (Renderer r in HighlightRenderers)
                {
                    BasisHighlightManager.Unhighlight(r);
                }
                return;
            }

            if (_highlightCloneSources != null)
            {
                SyncCloneActiveState();
            }

            foreach (Renderer r in HighlightRenderers)
            {
                if (r != null && r.gameObject.activeInHierarchy)
                {
                    BasisHighlightManager.Highlight(r, Kind);
                }
            }
        }

        /// <inheritdoc />
        public override BasisTargetKind Kind => BasisTargetKind.Take;

        /// <inheritdoc />
        protected internal override void OnAimedAt(Vector3 point)
        {
            if (!ShowHighlightOnHover || HighlightRenderers == null)
            {
                return;
            }

            float span = 0f;
            foreach (Renderer r in HighlightRenderers)
            {
                if (r != null && r.gameObject.activeInHierarchy)
                {
                    span = Mathf.Max(span, BasisHighlightManager.SpanFrom(r, point));
                }
            }
            foreach (Renderer r in HighlightRenderers)
            {
                BasisHighlightManager.SetContact(r, point, span);
            }
        }

        private void PulseHighlight()
        {
            if (!ShowHighlightOnHover || IsUnmarked || HighlightRenderers == null)
            {
                return;
            }

            foreach (Renderer r in HighlightRenderers)
            {
                if (r != null && r.gameObject.activeInHierarchy)
                {
                    BasisHighlightManager.Pulse(r);
                }
            }
        }

        /// <inheritdoc />
        public override bool CanHover(BasisInput input)
        {
            // Prop pickup disabled in settings blocks grabbing a prop you aren't already holding (you can still drop one).
            if (BasisSettingsDefaults.DisablePropPickup.RawValue && !Inputs.AnyInteracting()) return false;
            // NOTE: see CanInteract note
            return InteractableEnabled &&
                (!Inputs.AnyInteracting() || CanSelfStealResolved) &&               // self-steal
                !PointerClaimedByUI(input) &&                               // didn't hit UI target this frame
                Inputs.IsInputAdded(input) &&                               // input exists
                input.TryGetRole(out BasisBoneTrackedRole role) &&          // has role
                Inputs.TryGetByRole(role, out BasisInputWrapper found) &&   // input exists within PlayerInteract system
                found.GetState() == BasisInteractInputState.Ignored &&      // in the correct state for hover
                IsWithinRange(found.BoneControl.InteractionWorldData.position, InteractRange) && // within range
                CanHoverInjected.AllTrue(input);                            // injected
        }

        /// <inheritdoc />
        public override bool CanInteract(BasisInput input)
        {
            // Prop pickup disabled in settings blocks grabbing a prop you aren't already holding (you can still drop one).
            if (BasisSettingsDefaults.DisablePropPickup.RawValue && !Inputs.AnyInteracting()) return false;
            // NOTE: Injected checks must be called at the end so that we can safely assume that at the time this was invoked, everything was valid.
            //       Important for net sync: pending steal requests shouldn't re-invoke with stale data.
            return InteractableEnabled &&
                (!Inputs.AnyInteracting() || CanSelfStealResolved) &&               // self-steal
                !PointerClaimedByUI(input) &&                               // didn't hit UI target this frame
                Inputs.IsInputAdded(input) &&                               // input exists
                input.TryGetRole(out BasisBoneTrackedRole role) &&          // has role
                Inputs.TryGetByRole(role, out BasisInputWrapper found) &&   // input exists within PlayerInteract system
                found.GetState() == BasisInteractInputState.Hovering &&     // only current hover can interact
                IsWithinRange(found.BoneControl.InteractionWorldData.position, InteractRange) && // within range
                CanInteractInjected.AllTrue(input);                         // injected
        }

        /// <summary>
        /// Grip never presses UI, so world UI behind a pickup that is already in the hand does not
        /// keep the hand from closing on it. Menus still do.
        /// </summary>
        public override bool PointerClaimedByUI(BasisInput input)
        {
            return base.PointerClaimedByUI(input) && (input.BasisUIRaycast.HitIsOverlay || !IsInHandReach(input));
        }

        private bool IsInHandReach(BasisInput input)
        {
            if (BasisPlayerInteract.IsDesktopCenterEye(input) || !input.HasControl || input.Control == null)
            {
                return false;
            }
            Vector3 hand = input.Control.InteractionWorldData.position;
            float radius = BasisPlayerInteract.AvatarScaledRange(GrabRadius);
            return (GetClosestPoint(hand) - hand).sqrMagnitude <= radius * radius;
        }

        /// <inheritdoc />
        public override bool CanDirectGrab(BasisInput input)
        {
            if (!base.CanDirectGrab(input)) return false;
            // Prop pickup disabled in settings blocks grabbing a prop you aren't already holding (you can still drop one).
            if (BasisSettingsDefaults.DisablePropPickup.RawValue && !Inputs.AnyInteracting()) return false;
            if (Inputs.AnyInteracting() && !CanSelfStealResolved) return false;
            return CanInteractInjected.AllTrue(input);
        }

        /// <summary>
        /// Called when hovering begins for an input. Promotes the input to the <c>Hovering</c> state,
        /// shows highlight, and invokes <see cref="BasisInteractableObject.OnHoverStartEvent"/>.
        /// </summary>
        /// <param name="input">The input source beginning hover.</param>
        public override void OnHoverStart(BasisInput input)
        {
            var found = Inputs.FindExcludeExtras(input);
            if (found != null && found.Value.GetState() != BasisInteractInputState.Ignored)
                BasisDebug.LogWarning(nameof(BasisPickupInteractable) + " input state is not ignored OnHoverStart, this shouldn't happen");
            var added = Inputs.ChangeStateByRole(found.Value.Role, BasisInteractInputState.Hovering);
            if (!added)
                BasisDebug.LogWarning(nameof(BasisPickupInteractable) + " did not find role for input on hover");

            OnHoverStartEvent?.Invoke(input);
            if (ShowHighlightOnHover && !IsUnmarked)
            {
                HighlightObject(true);
            }
        }

        /// <summary>
        /// Called when hover ends for an input. Optionally clears state if interaction won't begin,
        /// hides highlight, and invokes <see cref="BasisInteractableObject.OnHoverEndEvent"/>.
        /// </summary>
        /// <param name="input">The input source ending hover.</param>
        /// <param name="willInteract">Whether interaction is about to begin.</param>
        public override void OnHoverEnd(BasisInput input, bool willInteract)
        {
            if (input.TryGetRole(out BasisBoneTrackedRole role) && Inputs.TryGetByRole(role, out _))
            {
                if (!willInteract)
                {
                    if (!Inputs.ChangeStateByRole(role, BasisInteractInputState.Ignored))
                    {
                        BasisDebug.LogWarning(nameof(BasisPickupInteractable) + " found input by role but could not remove by it, this is a bug.");
                    }
                }
                OnHoverEndEvent?.Invoke(input, willInteract);
                // Keep the highlight on while another input is still hovering this object.
                if (!AnyOtherInputHovering(role))
                {
                    HighlightObject(false);
                }
            }
        }

        /// <summary>
        /// Begins interaction: handles self-steal, toggles physics/gravity, configures the parent constraint
        /// offsets based on the current input pose, and enables evaluation.
        /// </summary>
        /// <param name="input">The input source starting interaction.</param>
        public override void OnInteractStart(BasisInput input)
        {
            if (InteractionTimerValidation() == false)
            {
                return;
            }

            if (BasisNetworkModeration.PropGrabbingBlockedLocally)
            {
                return;
            }

            // Clean up interacting ourselves (system won't do this for us) when self-steal is allowed.
            if (CanSelfStealResolved)
                Inputs.ForEachWithState(OnInteractEnd, BasisInteractInputState.Interacting);

            if (input.TryGetRole(out BasisBoneTrackedRole role) && Inputs.TryGetByRole(role, out BasisInputWrapper wrapper))
            {
                BasisDebug.Log("InteractStart: " + wrapper.GetState(), BasisDebug.LogTag.Pickups);
                if (wrapper.GetState() == BasisInteractInputState.Hovering)
                {
                    Vector3 inPos = wrapper.BoneControl.InteractionWorldData.position;
                    Quaternion inRot = wrapper.BoneControl.InteractionWorldData.rotation;
                    _weldedHold = TryGetWeldHandPose(wrapper, out Vector3 weldHandPos, out Quaternion weldHandRot);
                    ReleaseFingerPose();
                    _fingerPoseLeft = wrapper.Role == BasisBoneTrackedRole.LeftHand;
                    _fingerWrapPending = _weldedHold && FingerPose == BasisPickupFingerPose.Automatic;
                    if (FingerPose == BasisPickupFingerPose.FixedLocation && (_fingerPoseLeft || wrapper.Role == BasisBoneTrackedRole.RightHand))
                    {
                        ApplyFixedFingerPose();
                    }
                    if (_weldedHold)
                    {
                        inPos = weldHandPos;
                        inRot = weldHandRot;
                    }
                    input.PlaySoundEffect("grab", SMModuleAudio.ActiveMenusVolume);
                    BeginHoldPhysics();

                    Inputs.ChangeStateByRole(wrapper.Role, BasisInteractInputState.Interacting);
                    RequiresUpdateLoop = true;
                    _pickupUseLastEffectiveState = false;
                    _pickupUsePendingRelease = BasisPlayerInteract.IsDesktopCenterEye(input) && HasState(input.CurrentInputState, InputKey);

                    transform.GetPositionAndRotation(out Vector3 restPos, out Quaternion restRot);
                    InputConstraint.SetRestPositionAndRotation(restPos, restRot);

                    transform.GetPositionAndRotation(out Vector3 ActivePosition, out Quaternion ActiveRotation);
                    _previousPosition = ActivePosition;
                    _previousRotation = ActiveRotation;
                    _throwSampleCount = 0;
                    _throwSampleHead = 0;

                    Vector3 offsetPos;
                    Quaternion offsetRot;
                    bool inDesktop = BasisDeviceManagement.IsUserInDesktop();
                    if (inDesktop)
                    {
                        EnableDesktopHandTracking();
                    }

                    if (_weldedHold && hingeAxis == BasisAxisType.None && TryGetGripOffsets(ActivePosition, ActiveRotation, out offsetPos, out offsetRot))
                    {
                        _gripAlignedHold = true;
                        InputConstraint.GlobalWeight = LerpToHandOnPickup ? 0f : 1f;
                        _flightProgress = 0f;
                        _lerping = LerpToHandOnPickup;
                    }
                    else
                    {
                        _gripAlignedHold = false;
                        if (LerpsToHand)
                        {
                            Vector3 lerpTarget = inPos;
                            if (inDesktop)
                            {
                                lerpTarget = inPos + inRot * (useMagicNumberHandOffset * BasisHeightDriver.AvatarToDefaultRatioScaledWithAvatarScale);
                            }
                            offsetPos = ComputeClosestBoundsOffset(lerpTarget, inRot, ActivePosition);
                            InputConstraint.GlobalWeight = 0f;
                            _flightProgress = 0f;
                            _lerping = true;
                        }
                        else
                        {
                            offsetPos = Quaternion.Inverse(inRot) * (ActivePosition - inPos);
                            InputConstraint.GlobalWeight = 1f;
                        }

                        offsetRot = Quaternion.Inverse(inRot) * ActiveRotation;
                    }

                    InputConstraint.SetOffsetPositionAndRotation(0, offsetPos, offsetRot);
                    _grabSourceRotation = inRot;
                    _grabPoint = LerpsToHand || _gripAlignedHold
                        ? -(Quaternion.Inverse(offsetRot) * offsetPos)
                        : Quaternion.Inverse(ActiveRotation) * (GetClosestPoint(inPos) - ActivePosition);
                    _hingeHandAngle = CurrentHingeAngle();
                    PlanFlight(input, ActivePosition, inPos + inRot * offsetPos);
                    TakeHeldPoint(input, inPos, ActivePosition, ActiveRotation);

                    InputConstraint.Enabled = true;
                    PulseHighlight();

                    OnInteractStartEvent?.Invoke(input);
                }
                else
                {
                    Debug.LogWarning("Input source interacted with ReparentInteractable without highlighting first.");
                }
            }
            else
            {
                BasisDebug.LogWarning("Did not find role for input on Interact start", BasisDebug.LogTag.Pickups);
            }

            // Clean up hovers if self-steal is disabled.
            if (!CanSelfStealResolved)
                Inputs.ForEachWithState(i => OnHoverEnd(i, false), BasisInteractInputState.Hovering);
        }

        /// <summary>
        /// Ends interaction: restores physics/gravity, applies release velocities if appropriate,
        /// disables the parent constraint, clears desktop manipulation state, and fires end events.
        /// </summary>
        /// <param name="input">The input source ending interaction.</param>
        public override void OnInteractEnd(BasisInput input)
        {
            if (enableAutoReturn)
            {
                if (_autoReturnCoroutine != null)
                {
                    StopCoroutine(_autoReturnCoroutine);
                }
                _autoReturnCoroutine = StartCoroutine(MoveAfterDelayCoroutine());
            }
            if (input.TryGetRole(out BasisBoneTrackedRole role) && Inputs.TryGetByRole(role, out BasisInputWrapper wrapper))
            {
                if (wrapper.GetState() == BasisInteractInputState.Interacting)
                {
                    UpdateHeldPoseFromInput(wrapper, false);
                    if (_pickupUseLastEffectiveState)
                    {
                        OnPickupUse?.Invoke(BasisPickUpUseMode.OnPickUpUseUp);
                    }
                    _pickupUseLastEffectiveState = false;
                    _pickupUsePendingRelease = false;

                    Inputs.ChangeStateByRole(wrapper.Role, BasisInteractInputState.Ignored);

                    RequiresUpdateLoop = false;
                    // cleanup Desktop Manipulation since InputUpdate isn't run again till next pickup
                    targetOffset = Vector3.zero;
                    if (pauseHead)
                    {
                        HeadLock.Remove(headPauseRequestName);
                        currentZoopVelocity = Vector3.zero;
                        pauseHead = false;
                    }

                    InputConstraint.Enabled = false;
                    _lerping = false;
                    LeaveHeldLine();
                    ReleaseFingerPose();
                    _weldedHold = false;
                    _gripAlignedHold = false;
                    InputConstraint.sources = new BasisConstraintSourceData[] { new() { weight = 1f } };

                    EndHoldPhysics();
                    BasisDebug.Log($"OnInteractEnd", BasisDebug.LogTag.Pickups);

                    if (BasisDeviceManagement.IsUserInDesktop())
                    {
                        DisableDesktopHandTracking();
                    }

                    OnInteractEndEvent?.Invoke(input);
                }
            }
        }

        protected virtual void BeginHoldPhysics()
        {
            if (RigidRef == null)
            {
                return;
            }
            if (KinematicWhileInteracting)
            {
                _previousKinematicValue = RigidRef.isKinematic;
                RigidRef.isKinematic = true;
            }
            else
            {
                _previousGravityValue = RigidRef.useGravity;
                RigidRef.useGravity = false;
            }
        }

        protected virtual void EndHoldPhysics()
        {
            if (RigidRef == null)
            {
                return;
            }
            if (KinematicWhileInteracting)
            {
                RigidRef.isKinematic = _previousKinematicValue;
            }
            else
            {
                RigidRef.useGravity = _previousGravityValue;
            }

            if (!RigidRef.isKinematic && hingeAxis == BasisAxisType.None)
            {
                OnDropVelocity();
            }
        }

        /// <summary>
        /// Applies the recorded release velocities to the rigidbody on drop,
        /// zeroing components that are below configured thresholds.
        /// </summary>
        private void OnDropVelocity()
        {
            if (!BasisSettingsDefaults.ThrowProps.RawValue)
            {
                RigidRef.linearVelocity = Vector3.zero;
                RigidRef.angularVelocity = Vector3.zero;
                return;
            }

            EvaluateThrow(out Vector3 linear, out Vector3 angular);

            if (linear.magnitude >= minLinearVelocity)
            {
                linear *= interactEndLinearVelocityMultiplier;
            }
            else
                linear = Vector3.zero;

            if (angular.magnitude >= minAngularVelocity)
            {
                angular *= interactEndAngularVelocityMultiplier;
            }
            else
                angular = Vector3.zero;

            linear *= BasisSettingsDefaults.ThrowStrength.RawValue;
            angular *= BasisSettingsDefaults.ThrowSpin.RawValue;
            float topSpeed = BasisSettingsDefaults.ThrowTopSpeed.RawValue;
            if (topSpeed < BasisSettingsDefaults.ThrowTopSpeedNoLimit)
            {
                linear = Vector3.ClampMagnitude(linear, topSpeed);
            }

            BasisDebug.Log($"Setting OnDrop velocity. Linear: {linear}, Angular: {angular}", BasisDebug.LogTag.Pickups);

            RigidRef.linearVelocity = linear;
            RigidRef.angularVelocity = angular;
        }

        /// <summary>
        /// Records instantaneous linear and angular velocity for this frame into the release history,
        /// based on current and previous pose. Samples taken while lerping to the hand are discarded,
        /// since that motion is the pickup closing on the grip rather than the player moving it.
        /// </summary>
        /// <param name="pos">Current world position.</param>
        /// <param name="rot">Current world rotation.</param>
        private void CalculateVelocity(Vector3 pos, Quaternion rot)
        {
            float delta = Time.deltaTime;
            if (delta <= 0f)
            {
                return;
            }

            Vector3 linear = (pos - _previousPosition) / delta;

            Quaternion deltaRotation = rot * Quaternion.Inverse(_previousRotation);
            deltaRotation.ToAngleAxis(out float angle, out Vector3 axis);

            angle = NormalizeAngle180(angle);

            Vector3 angular = axis * (angle * Mathf.Deg2Rad) / delta;

            _previousPosition = pos;
            _previousRotation = rot;

            // The flight's own speed is not a throw, the step that lands it included.
            if (_lerping || _justLanded)
            {
                _justLanded = false;
                return;
            }

            _throwSamples[_throwSampleHead] = new BasisThrowSample { Linear = linear, Angular = angular, Delta = delta };
            _throwSampleHead = (_throwSampleHead + 1) % k_ThrowSampleCapacity;
            if (_throwSampleCount < k_ThrowSampleCapacity)
            {
                _throwSampleCount++;
            }
        }

        /// <summary>
        /// Picks the strongest short motion window out of the recorded hold samples. Releasing is a button
        /// press that lands after the swing has peaked, so the frame the drop is detected on is usually the
        /// slowest of the throw; scanning back over <see cref="throwLookbackSeconds"/> recovers the actual
        /// swing instead of the follow-through.
        /// </summary>
        /// <param name="linear">Outputs the windowed linear velocity, or zero when no motion was recorded.</param>
        /// <param name="angular">Outputs the windowed angular velocity, or zero when no motion was recorded.</param>
        private void EvaluateThrow(out Vector3 linear, out Vector3 angular)
        {
            linear = Vector3.zero;
            angular = Vector3.zero;

            int count = _throwSampleCount;
            if (count == 0)
            {
                return;
            }

            float window = Mathf.Max(throwWindowSeconds, 0.0001f);
            float lookback = Mathf.Max(throwLookbackSeconds, window);
            float bestSpeed = -1f;
            float endAge = 0f;

            for (int end = count - 1; end >= 0; end--)
            {
                if (end < count - 1)
                {
                    endAge += GetThrowSample(end + 1).Delta;
                }
                if (endAge > lookback)
                {
                    break;
                }

                Vector3 sumLinear = Vector3.zero;
                Vector3 sumAngular = Vector3.zero;
                float span = 0f;
                for (int start = end; start >= 0; start--)
                {
                    BasisThrowSample sample = GetThrowSample(start);
                    sumLinear += sample.Linear * sample.Delta;
                    sumAngular += sample.Angular * sample.Delta;
                    span += sample.Delta;
                    if (span < window && start > 0)
                    {
                        continue;
                    }

                    Vector3 candidate = sumLinear / span;
                    float speed = candidate.sqrMagnitude;
                    if (speed > bestSpeed)
                    {
                        bestSpeed = speed;
                        linear = candidate;
                        angular = sumAngular / span;
                    }
                    break;
                }
            }
        }

        /// <summary>
        /// Reads a recorded release sample, where index 0 is the oldest retained sample.
        /// </summary>
        private BasisThrowSample GetThrowSample(int index)
        {
            int slot = (_throwSampleHead - _throwSampleCount + index) % k_ThrowSampleCapacity;
            if (slot < 0)
            {
                slot += k_ThrowSampleCapacity;
            }
            return _throwSamples[slot];
        }

        private static Vector3 SnapPositionToGrid(Vector3 position, float size)
        {
            if (size <= 0f)
                return position;
            return new Vector3(
                Mathf.Round(position.x / size) * size,
                Mathf.Round(position.y / size) * size,
                Mathf.Round(position.z / size) * size);
        }

        private static Quaternion SnapRotationToDegrees(Quaternion rotation, float degrees)
        {
            if (degrees <= 0f)
                return rotation;
            Vector3 euler = rotation.eulerAngles;
            euler.x = Mathf.Round(euler.x / degrees) * degrees;
            euler.y = Mathf.Round(euler.y / degrees) * degrees;
            euler.z = Mathf.Round(euler.z / degrees) * degrees;
            return Quaternion.Euler(euler);
        }

        /// <summary>
        /// Normalizes an angle into the (-180, 180] range, so a small rotation the short way round is not
        /// read as a near-full rotation the long way round.
        /// </summary>
        /// <param name="angle">Angle in degrees.</param>
        /// <returns>Angle normalized to (-180, 180].</returns>
        private static float NormalizeAngle180(float angle)
        {
            angle %= 360f;
            if (angle > 180f)
                angle -= 360f;
            else if (angle < -180f)
                angle += 360f;
            return angle;
        }

        /// <summary>
        /// Per-frame input update while interacting. Drives constraint evaluation, desktop controls,
        /// and invokes <see cref="OnPickupUse"/> depending on trigger states.
        /// </summary>
        public override void InputUpdate()
        {
            if (!GetActiveInteracting(out BasisInputWrapper interactingInput)) return;

            UpdateHeldPoseFromInput(interactingInput, true);
        }

        /// <summary>
        /// A pickup already at the hand snaps in at once. One taken from further off flies over
        /// along the curve of the beam, and the hand swings it further out on the way. See <see cref="BasisGrabCurve"/>.
        /// </summary>
        private void PlanFlight(BasisInput input, Vector3 from, Vector3 to)
        {
            _flightDuration = lerpToHandDuration;
            _steeredFlight = false;
            _justLanded = false;

            float away = Vector3.Distance(from, to) - BasisPlayerInteract.AvatarScaledRange(FlightNearDistance);
            if (away <= 0f || !BasisSettingsDefaults.InteractionMotion.RawValue)
            {
                return;
            }
            _flightDuration = FlightDuration(BasisPlayerInteract.AvatarScaledRange(1f), away);
            _steeredFlight = true;
            _flightSource = from;
            _flightPlayerStart = PlayerPosition();
            _flightCurve = BasisPlayerInteract.CurveOf(input);
            _flightBend = Vector3.zero;
            if (_flightCurve != null)
            {
                _flightAim = _flightCurve.TrailAt(from);
                _flightBend = _flightCurve.Bend(_flightAim, Vector3.Distance(from, to));
            }
        }

        private static Vector3 PlayerPosition()
        {
            return BasisLocalPlayer.Instance != null ? BasisLocalPlayer.Instance.transform.position : Vector3.zero;
        }

        /// <summary>
        /// Where this is while it is still on its way to the hand, and how the part of the curve between
        /// there and the hand bends.
        /// </summary>
        internal bool TryGetFlight(out Vector3 position, out Vector3 bend)
        {
            float left = 1f - InputConstraint.GlobalWeight;
            position = _previousPosition;
            bend = _flightBend * (left * left);
            return _lerping && _steeredFlight;
        }

        /// <summary>Remembers where the beam took hold of it. What comes to the hand is held where the hand is.</summary>
        private void TakeHeldPoint(BasisInput input, Vector3 hand, Vector3 position, Quaternion rotation)
        {
            _comesToHand = (LerpsToHand || _gripAlignedHold) && constrainToAxis == BasisAxisType.None;
            LeaveHeldLine();
            if (_comesToHand)
            {
                _heldPoint = transform.InverseTransformPoint(position + rotation * _grabPoint);
                return;
            }
            if (IsInHandReach(input) || !BasisPlayerInteract.TryGetTargetPoint(input, out Vector3 aimed))
            {
                aimed = hand;
            }
            _heldPoint = transform.InverseTransformPoint(GetClosestPoint(aimed));
        }

        private void LeaveHeldLine()
        {
            _away = false;
            _stickPushed = false;
            _stickIsScripts = false;
            _swing.Stop();
        }

        /// <summary>A script of this object reads the stick of the hand that holds it: the stick is the script's until it is let go of.</summary>
        public void LeaveStickToScript() => _stickIsScripts = true;

        private Vector3 HeldOffset => Vector3.Scale(_heldPoint, transform.lossyScale);

        /// <summary>
        /// Where the beam holds this while it is held at a distance, and where the hand alone would have that point.
        /// False for what is at the hand.
        /// </summary>
        internal bool TryGetHeldLine(out Vector3 end, out Vector3 aim)
        {
            end = _away ? transform.TransformPoint(_heldPoint) : default;
            aim = _heldAim;
            return _away;
        }

        /// <summary>How long the beam to a point of it is. On desktop a hold turns about the eye and the beam leaves the hand.</summary>
        private static float BeamLength(Vector3 hand, Vector3 point, bool desktop) => Vector3.Distance(desktop ? DesktopHandWorldPosition : hand, point);

        private bool StaysAway(float beam) => BasisHeldSwing.IsAway(beam, BasisPlayerInteract.AvatarScaledRange(1f), _away);

        /// <summary>Lets it trail the hand on the end of the beam. A <paramref name="level"/> one does not tip with it.</summary>
        private void Swing(Vector3 hand, float beam, Vector3 offset, bool level, ref Vector3 position, ref Quaternion rotation)
        {
            float give = BasisHeldSwing.Give;
            if (give <= 0f)
            {
                _swing.Stop();
                return;
            }

            Matrix4x4 player = BasisLocalPlayer.localToWorldMatrix;
            Quaternion facing = player.rotation;
            // Letting go reads the pose again in the same frame.
            if (_swingFrame != Time.frameCount)
            {
                _swingFrame = Time.frameCount;
                Vector3 origin = player.GetPosition();
                Quaternion inverse = Quaternion.Inverse(facing);
                _heldLag = _swing.Follow(inverse * (hand - origin), inverse * (_heldAim - origin), give, BasisPlayerInteract.AvatarScaledRange(1f), Time.deltaTime, beam);
            }

            Vector3 point = _heldAim + facing * _heldLag;
            if (!level)
            {
                rotation = Quaternion.FromToRotation(_heldAim - hand, point - hand) * rotation;
            }
            position = point - rotation * offset;
        }

        /// <summary>The stick of the holding hand moves what it holds at a distance along the beam.</summary>
        private void PollStick(BasisInputWrapper hand)
        {
            // One that has just reached the hand keeps the stick until it rests, or the player would walk off with it.
            bool wanted = (_away || _stickPushed) && !_comesToHand && !_stickIsScripts && HoldFollowsHand && DesktopZoopSpeed > 0f;
            _stickPushed = false;
            if (!wanted || InputKey == BasisInputKey.Primary2DAxis || InputKey == BasisInputKey.Primary2DAxisClick)
            {
                return;
            }

            float push = BasisPanelJoystickBind.HeldPush(hand.Role, this, hand.Source.CurrentInputState.Primary2DAxisRaw);
            _stickPushed = push != 0f;
            // Over a menu the same stick scrolls.
            if (!_stickPushed || BasisOneHanded.PointsAtUI(hand.Role))
            {
                return;
            }

            ref BasisConstraintSourceData source = ref InputConstraint.sources[0];
            Vector3 held = source.positionOffset + source.rotationOffset * HeldOffset;
            float distance = held.magnitude;
            if (distance <= 1e-4f)
            {
                return;
            }
            float metre = BasisPlayerInteract.AvatarScaledRange(1f);
            float max = DesktopZoopMaxDistance + BasisHeightDriver.FallbackHeightInMeters / 2f;
            float next = BasisHeldSwing.Push(distance, push, DesktopZoopSpeed, DesktopZoopMinDistance, max, metre, Time.deltaTime);
            source.positionOffset += held * (next / distance - 1f);
        }

        internal static float FlightDuration(float metre, float distance)
        {
            return Mathf.Min(lerpToHandDuration + distance / metre * FlightTimePerMetre, FlightMaxDuration);
        }

        private void UpdateHeldPoseFromInput(BasisInputWrapper interactingInput, bool pollControls)
        {
            if (pollControls && _lerping)
            {
                // The further the hand swings it out, the longer it is in the air.
                float swing = _steeredFlight ? _flightBend.magnitude / BasisPlayerInteract.AvatarScaledRange(1f) * FlightSwingTimePerMetre : 0f;
                float duration = _flightDuration + Mathf.Min(swing, FlightMaxSwingTime) * BasisSettingsDefaults.GrabSwingTime.RawValue;
                float speed = _steeredFlight ? BasisSettingsDefaults.GrabSpeed.RawValue : 1f;
                _flightProgress += Time.deltaTime * speed / duration;
                float t = Mathf.Clamp01(_flightProgress);
                // Sets off gently and keeps gaining speed until the hand catches it.
                InputConstraint.GlobalWeight = _steeredFlight ? Mathf.Pow(t, 1f + BasisSettingsDefaults.GrabMomentum.RawValue) : t * t;
                if (t >= 1f)
                {
                    _lerping = false;
                    _justLanded = true;
                }
            }

            Vector3 inPos;
            Quaternion inRot = interactingInput.BoneControl.InteractionWorldData.rotation;
            bool inDesktop = BasisDeviceManagement.IsUserInDesktop();

            if (inDesktop && LerpsToHand)
            {
                inPos = useHandBoneControl.OutgoingWorldData.position
                        + interactingInput.BoneControl.OutgoingWorldData.rotation * useMagicNumberItemDelta * BasisHeightDriver.AvatarToDefaultRatioScaledWithAvatarScale;
            }
            else
            {
                inPos = interactingInput.BoneControl.InteractionWorldData.position;
            }

            bool weldLost = false;
            if (_weldedHold && BasisLocalAvatarDriver.CurrentlyTposing)
            {
                RebaseHoldOntoSource(inPos, inRot);
            }
            if (_weldedHold)
            {
                if (TryGetWeldHandPose(interactingInput, out Vector3 weldHandPos, out Quaternion weldHandRot))
                {
                    inPos = weldHandPos;
                    inRot = weldHandRot;
                }
                else
                {
                    weldLost = true;
                }
            }

            if (inDesktop)
            {
                if (pollControls)
                {
                    PollDesktopControl(Inputs.desktopCenterEye.Source);
                }
            }
            else if (pollControls)
            {
                // If trigger pulled on opposing input, scale object based on hand distance
                if (enableScaleWithGesture && GetOppositeInteracting(out BasisInputWrapper opposingInput))
                {
                    if (HasState(opposingInput.Source.CurrentInputState, InputKey))
                    {
                        float distanceBetweenHands = BasisPickupHelpers.GetNormalizedDistanceBetweenHands(Inputs);
                        if (_previousDistance == -1)
                        {
                            _previousDistance = distanceBetweenHands;
                        }
                        else
                        {
                            float delta = math.abs(_previousDistance - distanceBetweenHands);
                            if (delta > 0.001f)
                            {
                                var scaleDirection = distanceBetweenHands > _previousDistance ? BasisTransform.Direction.Embiggen : BasisTransform.Direction.Ensmallen;
                                float referenceScale = GestureScaleReference;
                                float minScale = (minScalePercent / 100) * referenceScale;
                                float maxScale = (maxScalePercent / 100) * referenceScale;
                                float stepSize = math.abs(minScale - maxScale) / 100f;
                                ApplyGestureScaleStep(scaleDirection, stepSize, minScale, maxScale);
                            }
                            _previousDistance = distanceBetweenHands;
                        }
                    }
                }
                else
                {
                    _previousDistance = -1;
                }
                PollStick(interactingInput);
            }

            if (pollControls)
            {
                // Pickup use is normal input polling, so release-time pose sampling skips it.
                // UI interaction and the desktop grab click suppress use until the input is released.
                BasisInput useSource = interactingInput.Source;
                bool uiActive =
                    (useSource.BasisUIRaycast != null && useSource.BasisUIRaycast.HadRaycastUITarget) ||
                    (BasisDirectTouch.Instance != null && BasisDirectTouch.Instance.IsDeviceTouching(useSource)) ||
                    IsPlacing(useSource);
                bool rawState = HasState(useSource.CurrentInputState, InputKey);

                bool effectiveState;
                if (uiActive)
                {
                    // If the button is held while entering/on UI, require a release before the next use fire
                    // so dragging the hand off UI while still held doesn't phantom-fire UseDown.
                    if (rawState) _pickupUsePendingRelease = true;
                    effectiveState = false;
                }
                else if (_pickupUsePendingRelease)
                {
                    if (!rawState) _pickupUsePendingRelease = false;
                    effectiveState = false;
                }
                else
                {
                    effectiveState = rawState;
                }

                bool lastEffective = _pickupUseLastEffectiveState;
                if (effectiveState && !lastEffective)
                {
                    BasisUserActivation.Note(this);
                    OnPickupUse?.Invoke(BasisPickUpUseMode.OnPickUpUseDown);
                }
                else if (!effectiveState && lastEffective)
                {
                    OnPickupUse?.Invoke(BasisPickUpUseMode.OnPickUpUseUp);
                }
                else if (effectiveState)
                {
                    OnPickupUse?.Invoke(BasisPickUpUseMode.OnPickUpStillDown);
                }
                _pickupUseLastEffectiveState = effectiveState;
            }

            if (weldLost)
            {
                return;
            }

            InputConstraint.UpdateSourcePositionAndRotation(0, inPos, inRot);

            if (InputConstraint.Evaluate(out Vector3 pos, out Quaternion rot))
            {
                Vector3 heldOffset = HeldOffset;
                _heldAim = pos + rot * heldOffset;
                if (hingeAxis != BasisAxisType.None)
                {
                    bool forceHingeSnap = BasisSettingsDefaults.ForceRotationSnap.RawValue;
                    SolveHingePose(pos + rot * _grabPoint, enableRotationSnap || forceHingeSnap
                        ? (forceHingeSnap ? BasisSettingsDefaults.RotationSnapDegrees.RawValue : rotationSnapDegrees) : 0f, out pos, out rot);
                    ApplyHeldPose(ref pos, ref rot);
                    CalculateVelocity(pos, rot);
                    _away = StaysAway(BeamLength(inPos, pos + rot * heldOffset, inDesktop));
                    return;
                }

                if (constrainToAxis != BasisAxisType.None)
                {
                    pos = FollowGrabPoint(pos, transform.rotation * _grabPoint, inRot * Quaternion.Inverse(_grabSourceRotation), InputConstraint.GlobalWeight);
                }

                if (_lerping && _steeredFlight && !IsMotionLocked)
                {
                    float weight = InputConstraint.GlobalWeight;
                    if (pollControls && _flightCurve != null)
                    {
                        // Walking carries the hand along too, which is not a swing.
                        Vector3 aim = _flightAim + PlayerPosition() - _flightPlayerStart;
                        Vector3 bend = _flightCurve.Bend(aim, Vector3.Distance(_flightSource, inPos));
                        _flightBend = BasisGrabCurve.Follow(_flightBend, bend, Time.deltaTime);
                    }
                    pos += BasisGrabCurve.Offset(_flightBend, weight);
                }

                bool forceRotationSnap = BasisSettingsDefaults.ForceRotationSnap.RawValue;
                bool rotationSnaps = enableRotationSnap || forceRotationSnap;
                if (HoldFollowsHand)
                {
                    float beam = BeamLength(inPos, _heldAim, inDesktop);
                    _away = CanBeHeldAway && (!_comesToHand || inDesktop) && !_lerping && StaysAway(beam);
                    if (_away && SwingsOnLine)
                    {
                        Swing(inPos, beam, heldOffset, rotationSnaps, ref pos, ref rot);
                    }
                    else
                    {
                        _swing.Stop();
                    }
                }

                bool forceGridSnap = BasisSettingsDefaults.ForceGridSnap.RawValue;
                if (enableGridSnap || forceGridSnap)
                {
                    pos = SnapPositionToGrid(pos, forceGridSnap ? BasisSettingsDefaults.GridSnapSize.RawValue : gridSnapSize);
                }
                if (rotationSnaps)
                {
                    rot = SnapRotationToDegrees(rot, forceRotationSnap ? BasisSettingsDefaults.RotationSnapDegrees.RawValue : rotationSnapDegrees);
                }

                if (constrainToAxis != BasisAxisType.None)
                {
                    ConstrainPoseToAxis(transform, constrainToAxis, _positionAtStart,
                        negativeTravelLimit, positiveTravelLimit, ref pos, ref rot);
                }

                ApplyHeldPose(ref pos, ref rot);
                CalculateVelocity(pos, rot);
                if (!HoldFollowsHand)
                {
                    _away = StaysAway(BeamLength(inPos, pos + rot * heldOffset, inDesktop));
                }
                if (_fingerWrapPending && !_lerping)
                {
                    ApplyFingerWrap(interactingInput, pos, rot);
                }
            }
        }
        private void ApplyFixedFingerPose()
        {
            BasisLocalPlayer player = BasisLocalPlayer.Instance;
            if (player == null || FixedFingerPose == null)
            {
                return;
            }
            HumanBodyBones first = _fingerPoseLeft ? HumanBodyBones.LeftThumbProximal : HumanBodyBones.RightThumbProximal;
            int count = Mathf.Min(FixedFingerPose.Length, BasisHandPoseGrid.FingerCount / 2);
            for (int f = 0; f < count; f++)
            {
                _fingerPoseApplied |= player.LocalHandDriver.SetFingerOverride(first + f * BasisHandPoseGrid.JointsPerFinger, FixedFingerPose[f], 1f);
            }
        }
        private void ApplyFingerWrap(BasisInputWrapper input, Vector3 position, Quaternion rotation)
        {
            _fingerWrapPending = false;
            BasisLocalPlayer player = BasisLocalPlayer.Instance;
            if (player == null || input.BoneControl == null || !input.BoneControl.HasIKWorldData)
            {
                return;
            }
            BasisCalibratedCoords wrist = input.BoneControl.IKWorldData;
            fingerWrapColliders ??= new BasisColliderGraspSurface();
            fingerWrapColliders.Set(gameObject, position, rotation);
            _fingerPoseApplied = player.LocalHandDriver.WrapFingers(_fingerPoseLeft, fingerWrapColliders, wrist.position, wrist.rotation) >= 0;
        }
        private void ReleaseFingerPose()
        {
            _fingerWrapPending = false;
            if (!_fingerPoseApplied)
            {
                return;
            }
            _fingerPoseApplied = false;
            BasisLocalPlayer player = BasisLocalPlayer.Instance;
            if (player != null)
            {
                player.LocalHandDriver.ClearHandOverrides(_fingerPoseLeft);
            }
        }
        protected virtual void ApplyHeldPose(ref Vector3 position, ref Quaternion rotation)
        {
            // Prefer Rigidbody movement when present to preserve physics consistency.
            if (RigidRef != null && !RigidRef.isKinematic)
            {
                RigidRef.Move(position, rotation);
            }
            else
            {
                transform.SetPositionAndRotation(position, rotation);
            }
        }

        internal static Vector3 FollowGrabPoint(Vector3 position, Vector3 grabOffset, Quaternion handTurn, float weight)
        {
            return position + weight * (handTurn * grabOffset - grabOffset);
        }

        internal static Vector3 AxisVector(BasisAxisType axis) => axis switch
        {
            BasisAxisType.X => Vector3.right,
            BasisAxisType.Y => Vector3.up,
            BasisAxisType.Z => Vector3.forward,
            _ => Vector3.zero,
        };

        private Vector3 HingeAxisInParent => _rotationAtStart * AxisVector(hingeAxis);

        private Quaternion HingeLocalRotation(float angle) => Quaternion.AngleAxis(angle, HingeAxisInParent) * _rotationAtStart;

        private float ClampHingeAngle(float angle) => math.clamp(angle, math.min(hingeMinAngle, hingeMaxAngle), math.max(hingeMinAngle, hingeMaxAngle));

        /// <summary>
        /// Signed hinge angle of the current local rotation from the starting rotation, in degrees. A turn past
        /// 180 is reported on whichever side of zero falls inside the hinge limits.
        /// </summary>
        internal float CurrentHingeAngle()
        {
            if (hingeAxis == BasisAxisType.None) return 0f;
            Quaternion turn = transform.localRotation * Quaternion.Inverse(_rotationAtStart);
            float angle = Mathf.DeltaAngle(0f, 2f * Mathf.Atan2(Vector3.Dot(new Vector3(turn.x, turn.y, turn.z), HingeAxisInParent), turn.w) * Mathf.Rad2Deg);
            float lo = math.min(hingeMinAngle, hingeMaxAngle), hi = math.max(hingeMinAngle, hingeMaxAngle);
            if (angle < lo && angle + 360f <= hi) angle += 360f;
            else if (angle > hi && angle - 360f >= lo) angle -= 360f;
            return angle;
        }

        /// <summary>
        /// Turns the hinge so the grabbed point faces <paramref name="targetGrabWorld"/> around the hinge axis.
        /// The hand angle is tracked unclamped and unwrapped, so swinging the hand past a limit holds the hinge
        /// there until the hand comes back, instead of flipping to the other limit.
        /// </summary>
        internal void SolveHingePose(Vector3 targetGrabWorld, float snapDegrees, out Vector3 position, out Quaternion rotation)
        {
            Transform parent = transform.parent;
            Vector3 axis = HingeAxisInParent;
            Vector3 toTarget = (parent != null ? parent.InverseTransformPoint(targetGrabWorld) : targetGrabWorld) - _positionAtStart;
            Vector3 from = Vector3.ProjectOnPlane(_rotationAtStart * _grabPoint, axis);
            Vector3 to = Vector3.ProjectOnPlane(toTarget, axis);
            if (from.sqrMagnitude > 1e-8f && to.sqrMagnitude > 1e-8f)
            {
                _hingeHandAngle += Mathf.DeltaAngle(_hingeHandAngle, Vector3.SignedAngle(from, to, axis));
            }
            float angle = ClampHingeAngle(_hingeHandAngle);
            if (snapDegrees > 0f)
            {
                angle = ClampHingeAngle(Mathf.Round(angle / snapDegrees) * snapDegrees);
            }
            Quaternion local = HingeLocalRotation(angle);
            position = parent != null ? parent.TransformPoint(_positionAtStart) : _positionAtStart;
            rotation = parent != null ? parent.rotation * local : local;
        }

        /// <summary>
        /// Constrains a proposed world-space pose to one axis in the target's parent space and keeps the
        /// target's current world rotation. The rotation must remain in world space because the resulting
        /// pose is applied through <see cref="Transform.SetPositionAndRotation(Vector3, Quaternion)"/> or
        /// <see cref="Rigidbody.Move(Vector3, Quaternion)"/>.
        /// </summary>
        internal static void ConstrainPoseToAxis(Transform target, BasisAxisType axis, Vector3 startLocalPosition,
            float negativeLimit, float positiveLimit, ref Vector3 position, ref Quaternion rotation)
        {
            Vector3 currentLocalPosition = target.localPosition;
            Vector3 proposedLocalPosition = target.parent != null
                ? target.parent.InverseTransformPoint(position)
                : position;

            switch (axis)
            {
                case BasisAxisType.X:
                    proposedLocalPosition = new Vector3(ClampToTravelLimit(proposedLocalPosition.x, startLocalPosition.x, negativeLimit, positiveLimit),
                        currentLocalPosition.y, currentLocalPosition.z);
                    break;
                case BasisAxisType.Y:
                    proposedLocalPosition = new Vector3(currentLocalPosition.x,
                        ClampToTravelLimit(proposedLocalPosition.y, startLocalPosition.y, negativeLimit, positiveLimit), currentLocalPosition.z);
                    break;
                case BasisAxisType.Z:
                    proposedLocalPosition = new Vector3(currentLocalPosition.x, currentLocalPosition.y,
                        ClampToTravelLimit(proposedLocalPosition.z, startLocalPosition.z, negativeLimit, positiveLimit));
                    break;
                case BasisAxisType.None:
                default:
                    return;
            }

            position = target.parent != null
                ? target.parent.TransformPoint(proposedLocalPosition)
                : proposedLocalPosition;
            rotation = target.rotation;
        }

        private static float ClampToTravelLimit(float proposed, float start, float negativeLimit, float positiveLimit)
        {
            return math.clamp(proposed, start - math.max(negativeLimit, 0f), start + math.max(positiveLimit, 0f));
        }

        /// <summary>
        /// VR weld source: when <see cref="WeldToHand"/> is enabled and a hand holds the object, returns the pose
        /// the object is welded to — the canonical hand frame from <see cref="BasisHandGrip"/>, anchored on the
        /// post-IK wrist so it tracks the rendered hand rather than the pre-IK target.
        ///
        /// The humanoid hand bone sits at the WRIST, so welding to it directly seats every object a palm-length
        /// behind the hand, sunk into the back of the wrist, and orients it by whatever bind rotation the avatar
        /// was rigged with. The hand frame is at the palm and built from joint positions instead.
        ///
        /// False for desktop (center-eye) holds, for an avatar the rig has no hand bone for, and before the first solve.
        /// </summary>
        protected void RebaseHoldOntoSource(Vector3 sourcePos, Quaternion sourceRot)
        {
            transform.GetPositionAndRotation(out Vector3 position, out Quaternion rotation);
            Quaternion inverseSource = Quaternion.Inverse(sourceRot);
            InputConstraint.SetOffsetPositionAndRotation(0, inverseSource * (position - sourcePos), inverseSource * rotation);
            InputConstraint.GlobalWeight = 1f;
            _lerping = false;
            _weldedHold = false;
            _gripAlignedHold = false;
            _grabSourceRotation = sourceRot;
            _grabPoint = Quaternion.Inverse(rotation) * (GetClosestPoint(sourcePos) - position);
        }

        protected bool TryGetWeldHandPose(BasisInputWrapper wrapper, out Vector3 position, out Quaternion rotation)
        {
            position = default;
            rotation = default;
            BasisBoneTrackedRole role = wrapper.Role;
            bool left = role == BasisBoneTrackedRole.LeftHand;
            if (!WeldToHand || BasisLocalAvatarDriver.CurrentlyTposing || (!left && role != BasisBoneTrackedRole.RightHand))
            {
                return false;
            }
            if (!BasisHandGrip.TryGetLocalFrame(wrapper.BoneControl, left, out BasisHandFrame frame))
            {
                return false;
            }
            position = frame.Position;
            rotation = frame.Rotation;
            return true;
        }

        /// <summary>
        /// Constraint offsets that land <see cref="GripPoint"/> exactly on the weld pose, so the object arrives
        /// gripped rather than merely nearby: solving <c>hand = (hand * offset) * grip</c> for the offset gives
        /// <c>offsetRot = inverse(gripLocalRot)</c> and <c>offsetPos = offsetRot * -gripLocalPos</c>. The grip
        /// vector is taken in the object's rotation frame rather than through <see cref="Transform.InverseTransformPoint"/>
        /// because the constraint applies it back without a scale term.
        ///
        /// Both ends of a networked hold solve this from the same prefab against their own copy of the hand
        /// frame, which is why an authored grip needs no pose on the wire at all.
        /// </summary>
        internal bool TryGetGripOffsets(Vector3 objectPos, Quaternion objectRot, out Vector3 offsetPos, out Quaternion offsetRot)
        {
            offsetPos = default;
            offsetRot = default;
            if (GripPoint == null)
            {
                return false;
            }
            GripPoint.GetPositionAndRotation(out Vector3 gripPos, out Quaternion gripRot);
            Quaternion inverseObject = Quaternion.Inverse(objectRot);
            offsetRot = Quaternion.Inverse(inverseObject * gripRot);
            offsetPos = offsetRot * -(inverseObject * (gripPos - objectPos));
            return true;
        }

        /// <summary>
        /// Returns whether the provided input is actively interacting with this object.
        /// </summary>
        /// <param name="input">Input to test.</param>
        public override bool IsInteractingWith(BasisInput input)
        {
            var found = Inputs.FindExcludeExtras(input);
            return found.HasValue && found.Value.GetState() == BasisInteractInputState.Interacting;
        }

        /// <summary>
        /// Returns whether the provided input is currently hovering this object.
        /// </summary>
        /// <param name="input">Input to test.</param>
        public override bool IsHoveredBy(BasisInput input)
        {
            var found = Inputs.FindExcludeExtras(input);
            return found.HasValue && found.Value.GetState() == BasisInteractInputState.Hovering;
        }

        /// <summary>
        /// Whether desktop middle click belongs to the derived interactable rather than to this
        /// object's drag-rotate. Both read the same <c>Secondary2DAxisClick</c>, so a subclass that
        /// binds it — the handheld camera's fly toggle — would otherwise spin the prop under the
        /// mouse on the way in.
        /// </summary>
        protected virtual bool DesktopMiddleClickReserved => false;

        /// <summary>
        /// Where a wheel step may take a held object: it stops at the limits. An object grabbed outside them (a large one held by
        /// its edge) is never pulled in by itself, and a step back toward the range always counts.
        /// </summary>
        public static float StepZoopDistance(float current, float next, float min, float max)
        {
            if (next > current)
            {
                return Mathf.Min(next, Mathf.Max(current, max));
            }
            return next < current ? Mathf.Max(next, Mathf.Min(current, min)) : current;
        }

        /// <summary>
        /// Handles desktop-only controls: mouse wheel zoom ("zoop"), Shift + mouse wheel scaling
        /// (when <see cref="enableScaleWithGesture"/> is on) and drag rotation.
        /// Temporarily pauses head/look rotation while rotating.
        /// </summary>
        /// <param name="DesktopEye">The desktop center-eye input wrapper.</param>
        private void PollDesktopControl(BasisInput DesktopEye)
        {
            // scroll zoop
            bool placing = IsPlacing(DesktopEye);
            float mouseScroll = placing ? 0f : DesktopEye.CurrentInputState.Secondary2DAxisDeadZoned.y; // only ever 1, 0, -1

            Vector3 currentOffset = InputConstraint.sources[0].positionOffset;
            if (targetOffset == Vector3.zero)
            {
                // Initialize the target offset the first time we interact.
                targetOffset = currentOffset;
            }

            bool scaleWithScroll = enableScaleWithGesture && Keyboard.current != null && Keyboard.current.shiftKey.isPressed;
            if (mouseScroll != 0 && scaleWithScroll)
            {
                var scaleDirection = mouseScroll > 0 ? BasisTransform.Direction.Embiggen : BasisTransform.Direction.Ensmallen;
                float referenceScale = GestureScaleReference;
                float minScale = (minScalePercent / 100) * referenceScale;
                float maxScale = (maxScalePercent / 100) * referenceScale;
                float stepSize = math.abs(minScale - maxScale) / k_DesktopScaleStepsAcrossRange;
                ApplyGestureScaleStep(scaleDirection, stepSize, minScale, maxScale);
            }
            else if (mouseScroll != 0)
            {
                Transform sourceTransform = BasisLocalCameraDriver.Instance.transform;

                Vector3 movement = DesktopZoopSpeed * mouseScroll * BasisLocalCameraDriver.Forward();
                Vector3 newTargetOffset = targetOffset + sourceTransform.InverseTransformVector(movement);

                // Enforce min/max distance along the source forward.
                float maxDistance = DesktopZoopMaxDistance + BasisHeightDriver.ScaledAvatarEyeHeight / 2;
                newTargetOffset.z = StepZoopDistance(targetOffset.z, newTargetOffset.z, DesktopZoopMinDistance, maxDistance);
                targetOffset = newTargetOffset;
            }

            var dampendOffset = Vector3.SmoothDamp(currentOffset, targetOffset, ref currentZoopVelocity, k_DesktopZoopSmoothing, k_DesktopZoopMaxVelocity);
            InputConstraint.sources[0].positionOffset = dampendOffset;

            if (DesktopEye.CurrentInputState.Secondary2DAxisClick && !DesktopMiddleClickReserved && !placing)
            {
                if (!pauseHead)
                {
                    HeadLock.Add(headPauseRequestName);
                    pauseHead = true;
                }

                // drag rotate
                var delta = Mouse.current.delta.ReadValue();
                Quaternion yRotation = Quaternion.AngleAxis(-delta.x * DesktopRotateSpeed, Vector3.up);
                Quaternion xRotation = Quaternion.AngleAxis(delta.y * DesktopRotateSpeed, Vector3.right);

                var rotation = yRotation * xRotation * InputConstraint.sources[0].rotationOffset;
                InputConstraint.sources[0].rotationOffset = rotation;
            }
            else if (pauseHead)
            {
                pauseHead = false;
                if (!HeadLock.Remove(headPauseRequestName))
                {
                    BasisDebug.LogWarning(nameof(BasisPickupInteractable) + " was unable to un-pause head movement, this is a bug!");
                }
            }
        }

        /// <summary>
        /// Retrieves the active interacting input wrapper, if any.
        /// </summary>
        /// <param name="BasisInputWrapper">Outputs the active wrapper when interaction is in progress.</param>
        /// <returns><see langword="true"/> if an input is actively interacting; otherwise <see langword="false"/>.</returns>
        private bool GetActiveInteracting(out BasisInputWrapper BasisInputWrapper)
        {
            switch (Inputs.desktopCenterEye.GetState())
            {
                case BasisInteractInputState.Interacting:
                    BasisInputWrapper = Inputs.desktopCenterEye;
                    return true;
                default:
                    // Check dominant hand first so the preferred hand wins when both are interacting
                    BasisInputWrapper dominant = BasisDominantHand.IsLeftHanded ? Inputs.leftHand : Inputs.rightHand;
                    BasisInputWrapper nonDominant = BasisDominantHand.IsLeftHanded ? Inputs.rightHand : Inputs.leftHand;
                    if (dominant.GetState() == BasisInteractInputState.Interacting)
                    {
                        BasisInputWrapper = dominant;
                        return true;
                    }
                    else if (nonDominant.GetState() == BasisInteractInputState.Interacting)
                    {
                        BasisInputWrapper = nonDominant;
                        return true;
                    }
                    else
                    {
                        BasisInputWrapper = new BasisInputWrapper();
                        return false;
                    }
            }
        }

        /// <summary>
        /// Retrieves the opposing active interacting input wrapper, if any. Intended for non-desktop inputs, should return the "opposite" hand from that holding the object
        /// </summary>
        /// <param name="BasisInputWrapper">Outputs the active wrapper when interaction is in progress.</param>
        /// <returns><see langword="true"/> if an input is actively interacting; otherwise <see langword="false"/>.</returns>
        private bool GetOppositeInteracting(out BasisInputWrapper BasisInputWrapper)
        {
            switch (Inputs.desktopCenterEye.GetState())
            {
                case BasisInteractInputState.Interacting:
                    BasisInputWrapper = Inputs.desktopCenterEye;
                    return true;
                default:
                    // Check dominant hand first; return the opposite hand
                    BasisInputWrapper dominant = BasisDominantHand.IsLeftHanded ? Inputs.leftHand : Inputs.rightHand;
                    BasisInputWrapper nonDominant = BasisDominantHand.IsLeftHanded ? Inputs.rightHand : Inputs.leftHand;
                    if (dominant.GetState() == BasisInteractInputState.Interacting)
                    {
                        BasisInputWrapper = nonDominant;
                        return true;
                    }
                    else if (nonDominant.GetState() == BasisInteractInputState.Interacting)
                    {
                        BasisInputWrapper = dominant;
                        return true;
                    }
                    else
                    {
                        BasisInputWrapper = new BasisInputWrapper();
                        return false;
                    }
            }
        }

        /// <summary>
        /// Unity destroy hook. Cleans up highlight objects and releases the loaded addressable material.
        /// </summary>
        public override void OnDestroy()
        {
            OnInteractStartEvent.RemoveListener(OnInteractionEventFired);

            Destroy(HighlightClone);
            base.OnDestroy();
        }

        /// <summary>
        /// Desktop drop for an auto-held pickup: right-click (center-eye secondary trigger).
        /// In VR the pickup is dropped by pressing grab again (handled in the interaction poller).
        /// Override to add a device-specific drop button.
        /// </summary>
        /// <param name="input">Input to test.</param>
        /// <returns>True when the desktop drop input is active.</returns>
        public override bool IsHoldDropTriggered(BasisInput input)
        {
            return input.TryGetRole(out var role) &&
                role == BasisBoneTrackedRole.CenterEye &&
                !IsPlacing(input) &&
                input.CurrentInputState.SecondaryTrigger > BasisTriggerPressure.IsHoldDropTriggeredThreshold;
        }

        /// <summary>While something new is being placed with this input, its buttons are not for what it holds.</summary>
        private static bool IsPlacing(BasisInput input) => input.BasisPointRaycaster != null && input.BasisPointRaycaster.BlocksOtherControl;

        private IEnumerator MoveAfterDelayCoroutine() {
            yield return new WaitForSeconds(delay);

            if (duration <= 0f)
            {
                transform.SetLocalPositionAndRotation(_positionAtStart, _rotationAtStart);
                transform.localScale = _scaleAtStart;
                yield break;
            }

            float elapsed = 0f;
            transform.GetLocalPositionAndRotation(out Vector3 startPos, out Quaternion startRot);
            Vector3 startScale = transform.localScale;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float easedT = useCustomCurve
                    ? customCurve.Evaluate(Mathf.Clamp01(elapsed / duration))
                    : BasisEasing.ApplyEasing(Mathf.Clamp01(elapsed / duration), easing);

                transform.SetLocalPositionAndRotation(
                    Vector3.Lerp(startPos, _positionAtStart, easedT),
                    Quaternion.Lerp(startRot, _rotationAtStart, easedT)
                );
                transform.localScale = Vector3.Lerp(startScale, _scaleAtStart, easedT);

                yield return null;
            }

            // Ensure final position exactly
            transform.SetLocalPositionAndRotation(_positionAtStart, _rotationAtStart);
            transform.localScale = _scaleAtStart;
        }

#if UNITY_EDITOR
        /// <summary>
        /// Editor-only validation to ensure required references are present and to initialize the constraint if missing.
        /// </summary>
        public void OnValidate()
        {
            string errPrefix = "Pickup Interactable needs component defined on self or given a reference for ";
            Collider[] colliders = GetColliders();
            if (colliders == null || colliders.Length == 0)
            {
                Debug.LogWarning(errPrefix + "Collider", gameObject);
            }
            if (InputConstraint == null)
            {
                InputConstraint = new BasisParentConstraint();
            }
            if (GripPoint != null && !GripPoint.IsChildOf(transform))
            {
                Debug.LogWarning("Pickup Interactable Grip Point must be on this object or a child of it, " +
                    "otherwise it does not move with the object and the grab will seat somewhere arbitrary.", gameObject);
            }
        }
#endif

        private void EnableDesktopHandTracking()
        {
            UpdateDominantHandValues();
            BasisLocalPlayer.Instance.OnLatePollData -= OverrideDesktopHandTarget;
            BasisLocalPlayer.Instance.OnLatePollData += OverrideDesktopHandTarget;
            useHandBoneControl.HasTracked = BasisHasTracked.HasTracker;
            useHandBoneControl.HasRigLayer = BasisHasRigLayer.HasRigLayer;
        }

        private void DisableDesktopHandTracking()
        {
            useHandBoneControl.HasTracked = BasisHasTracked.HasNoTracker;
            useHandBoneControl.HasRigLayer = BasisHasRigLayer.HasNoRigLayer;
            BasisLocalPlayer.Instance.OnLatePollData -= OverrideDesktopHandTarget;
        }

        private void OverrideDesktopHandTarget()
        {
            useHandBoneControl.SetIncoming(
                DesktopHandPosition(useMagicNumberHandOffset),
                BasisLocalBoneDriver.EyeControl.IncomingData.rotation * useMagicNumberHandRotation);
        }

        private static Vector3 DesktopHandPosition(Vector3 offset)
        {
            BasisCalibratedCoords eye = BasisLocalBoneDriver.EyeControl.IncomingData;
            return eye.position + eye.rotation * (offset * BasisHeightDriver.AvatarToDefaultRatioScaledWithAvatarScale);
        }

        /// <summary>Where the dominant hand holds things on desktop, whether or not it is holding anything.</summary>
        public static Vector3 DesktopHandWorldPosition => BasisLocalPlayer.localToWorldMatrix.MultiplyPoint3x4(
            DesktopHandPosition(BasisDominantHand.IsLeftHanded ? magicNumberHandOffsetLeft : magicNumberHandOffsetRight));

        private void UpdateDominantHandValues()
        {
            useHandBoneControl = BasisDominantHand.IsLeftHanded ? BasisLocalBoneDriver.LeftHandControl : BasisLocalBoneDriver.RightHandControl;
            useMagicNumberHandOffset = BasisDominantHand.IsLeftHanded ? magicNumberHandOffsetLeft : magicNumberHandOffsetRight;
            useMagicNumberHandRotation = BasisDominantHand.IsLeftHanded ? magicNumberHandRotationLeft : magicNumberHandRotationRight;
            useMagicNumberItemDelta = BasisDominantHand.IsLeftHanded ? magicNumberItemDeltaLeft : magicNumberItemDeltaRight;
        }

        /// <summary>
        /// Computes a constraint offset so that the closest point on the object's collider bounds
        /// aligns with the hand, rather than the object center.
        /// </summary>
        private Vector3 ComputeClosestBoundsOffset(Vector3 inPos, Quaternion handRot, Vector3 objectPos)
        {
            Collider[] colliders = GetColliders();
            if (colliders == null || colliders.Length == 0)
                return Quaternion.Inverse(handRot) * (objectPos - inPos);

            Vector3 bestPoint = inPos;
            float bestDistSq = float.MaxValue;
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider col = colliders[i];
                if (col == null || !col.enabled || !col.gameObject.activeInHierarchy) continue;
                if (col.isTrigger && !SeatByTriggerColliders) continue;
                if (!TryClosestSurfacePoint(col, inPos, out Vector3 point)) continue;
                float distSq = (point - inPos).sqrMagnitude;
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    bestPoint = point;
                }
            }
            return Quaternion.Inverse(handRot) * (objectPos - bestPoint);
        }

        /// <summary>
        /// Nearest point on a collider's surface, or false when it cannot supply one — a hand already
        /// inside the collider, which <see cref="Collider.ClosestPoint"/> answers by handing the query
        /// point straight back. Non-convex MeshColliders are unsupported there and answer the same way,
        /// so they project onto the mesh's local bounds instead; a distance grab then still seats the
        /// object rather than scoring a zero distance and cancelling the seat.
        /// </summary>
        private static bool TryClosestSurfacePoint(Collider col, Vector3 query, out Vector3 point)
        {
            const float epsilonSq = 1e-8f;
            if (col is MeshCollider mesh && !mesh.convex)
            {
                Mesh shared = mesh.sharedMesh;
                if (shared == null)
                {
                    point = query;
                    return false;
                }
                Transform ct = col.transform;
                point = ct.TransformPoint(shared.bounds.ClosestPoint(ct.InverseTransformPoint(query)));
                return (point - query).sqrMagnitude > epsilonSq;
            }

            point = col.ClosestPoint(query);
            return (point - query).sqrMagnitude > epsilonSq;
        }

        /// <summary>
        /// Mirrors each generated highlight clone's active state onto its source collider, so a
        /// child toggled off after <see cref="Start"/> stops contributing to the outline.
        /// </summary>
        private void SyncCloneActiveState()
        {
            int count = Mathf.Min(HighlightRenderers.Length, _highlightCloneSources.Length);
            for (int i = 0; i < count; i++)
            {
                Renderer r = HighlightRenderers[i];
                if (r == null)
                {
                    continue;
                }

                Collider source = _highlightCloneSources[i];
                bool wanted = source != null && source.enabled && source.gameObject.activeInHierarchy;
                GameObject clone = r.gameObject;
                if (clone.activeSelf != wanted)
                {
                    clone.SetActive(wanted);
                }
            }
        }

        protected void CalculateHighlightRenderers()
        {
            HighlightObject(false);
            if (HighlightClone != null)
            {
                DestroyImmediate(HighlightClone);
            }

            _highlightCloneSources = null;
            HighlightRenderers = System.Array.FindAll(GetComponentsInChildren<Renderer>(true), r => r is MeshRenderer || r is SkinnedMeshRenderer);

            // If no mesh was found and GenerateColliderMesh is true
            if (GenerateColliderMesh && (HighlightRenderers == null || HighlightRenderers.Length == 0))
            {
                Collider[] colliders = GetColliders();
                if (colliders is { Length: > 0 })
                {
                    HighlightClone = new GameObject(k_CloneName);
                    Transform parent = HighlightClone.transform;
                    parent.SetParent(transform, false);

                    List<MeshRenderer> cloneRenderers = new(colliders.Length);
                    List<Collider> cloneSources = new(colliders.Length);
                    foreach (Collider col in colliders)
                    {
                        if (col == null)
                        {
                            continue;
                        }

                        GameObject newClone = BasisColliderClone.CloneColliderMesh(col, col.name);
                        if (newClone == null)
                        {
                            continue;
                        }

                        newClone.SetActive(true);
                        newClone.transform.SetParent(parent, true);

                        foreach (MeshRenderer r in newClone.GetComponentsInChildren<MeshRenderer>(true))
                        {
                            r.enabled = false; // renderer does not be enabled for highlight feature
                            cloneRenderers.Add(r);
                            cloneSources.Add(col);
                        }
                    }

                    HighlightRenderers = cloneRenderers.ToArray();
                    _highlightCloneSources = cloneSources.ToArray();

                    HighlightClone.SetActive(false);
                }
            }

            if (HighlightRenderers == null || HighlightRenderers.Length == 0)
            {
                BasisDebug.LogWarning("Pickup Interactable could not find or generate any mesh renderers. Highlights will be broken");
            }
        }

        /// <summary>
        /// Convenience method to force a drop by clearing all influencers.
        /// </summary>
        public void Drop() => ClearAllInfluencing();
    }

    /// <summary>
    /// Helper extension for evaluating a list of boolean predicates against a single argument.
    /// </summary>
    internal static class PickupListExt
    {
        /// <summary>
        /// Returns <see langword="true"/> only if every predicate in <paramref name="list"/> returns
        /// <see langword="true"/> when invoked with <paramref name="arg"/>.
        /// </summary>
        /// <typeparam name="T">Argument type.</typeparam>
        /// <param name="list">List of predicates.</param>
        /// <param name="arg">Argument to pass to each predicate.</param>
        /// <returns>Whether all predicates returned true.</returns>
        internal static bool AllTrue<T>(this IList<Func<T, bool>> list, T arg)
        {
            int count = list.Count;
            for (int i = 0; i < count; i++)
            {
                if (!list[i].Invoke(arg))
                    return false;
            }
            return true;
        }
    }
}
