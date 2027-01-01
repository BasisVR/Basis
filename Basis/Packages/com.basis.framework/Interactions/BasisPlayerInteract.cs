using Unity.Scripting.LifecycleManagement;
using Basis.BasisUI;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.TransformBinders.BoneControl;
using Basis.Scripts.UI;
using System.Collections.Generic;
using System.Linq;
using Unity.Burst;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace Basis.Scripts.BasisSdk.Interactions
{
    [AutoStaticsCleanup]
    public partial class BasisPlayerInteract : MonoBehaviour
    {
        public static LayerMask IgnoreRaycasting;
        public static LayerMask playerLayer;
        public static LayerMask LocalPlayerAvatar;
        public static LayerMask Mask;
        public static LayerMask IgnoredByInteractable;

        public static QueryTriggerInteraction TriggerInteraction = QueryTriggerInteraction.UseGlobal;

        [Tooltip("How far the player can interact with objects. Must hold that raycastDistance > hoverRadius")]
        public static float raycastDistance = 5.0f;

        [Tooltip("How far the player Hover.")]
        public static float hoverRadius = 0.5f;

        // NOTE: this needs to be >= max number of colliders it can potentially hit in a scene, otherwise it will behave oddly
        public static int k_MaxPhysicHitCount = 128;
        public static bool OnlySortClosest = false;

        public static int OverlayUILayer;
        public static int HandHeldCameraUILayer;

        [Tooltip("Search radius for direct grab detection around hand bones")]
        public static float grabSearchRadius = 0.25f;

        /// <summary>
        /// Interaction ranges (hover, grab search, cosmetic line offsets) are authored in metres for a
        /// default-size avatar. Scale them with the avatar so a shrunken player doesn't hover/grab
        /// across the room — the unscaled 0.5 m hover bubble on a tiny avatar lit the interaction line
        /// toward random props while pointing at UI ("the line points the wrong direction").
        /// </summary>
        public static float AvatarScaledRange(float baseRange)
        {
            float s = BasisHeightDriver.AvatarToDefaultRatioScaledWithAvatarScale;
            if (float.IsNaN(s) || float.IsInfinity(s) || s <= 0f)
            {
                s = 1f;
            }
            return baseRange * s;
        }

        public static float RaycastVisualStartForwardOffset = 0.06f;

        public static Vector3 RayVisualStart(Vector3 origin, Vector3 end)
        {
            Vector3 delta = end - origin;
            float distance = delta.magnitude;
            if (distance <= 1e-4f)
            {
                return origin;
            }
            float applied = Mathf.Min(AvatarScaledRange(RaycastVisualStartForwardOffset), distance * 0.5f);
            return origin + (delta / distance) * applied;
        }

        [NoAutoStaticsCleanup] private static readonly Collider[] _grabHitBuffer = new Collider[32];
        [NoAutoStaticsCleanup] private static readonly RaycastHit[] _sweepHitBuffer = new RaycastHit[64];
        [NoAutoStaticsCleanup] private static readonly RaycastHit[] _sightHitBuffer = new RaycastHit[16];

        /// <summary>Depth in metres past which the aim sweep stops widening.</summary>
        private const float SweepConeDepth = 3f;
        private const float SightSlack = 0.02f;
        private const float SqueezeStartThreshold = 0.1f;

        [SerializeField]
        public BasisInteractInput[] InteractInputs = new BasisInteractInput[] { };

        public static Material LineMaterial;
        private static AsyncOperationHandle<Material> asyncOperationLineMaterial;

        public static float interactLineWidth = 1f;
        public static bool renderInteractLines = true;

        public static string LoadMaterialAddress = "Interactable/InteractLineMat.mat";

        private const int k_UpdatePriority = 201;

        public static BasisPlayerInteract Instance;

        private BasisDirectTouch _directTouch;
        /// <summary>What every beam and dot is drawn with, on menus too.</summary>
        public BasisPointerVisual.Shared PointerAssets;

        private void Awake()
        {
            IgnoreRaycasting = LayerMask.NameToLayer("Ignore Raycast");
            playerLayer = LayerMask.NameToLayer("Player");
            LocalPlayerAvatar = LayerMask.NameToLayer("LocalPlayerAvatar");

            IgnoredByInteractable = LayerMask.NameToLayer("IgnoredByInteractable");
            OverlayUILayer = LayerMask.NameToLayer(BasisPointRaycaster.OverlayUI);
            HandHeldCameraUILayer = BasisLayerMapper.HandHeldCameraUILayer;
            // Create a LayerMask that includes all layers
            LayerMask allLayers = ~0;

            // Exclude the "Ignore Raycast", "Player", and "LocalPlayerAvatar" layers
            Mask = allLayers &
                   ~(1 << (int)IgnoreRaycasting) &
                   ~(1 << (int)playerLayer) &
                   ~(1 << (int)IgnoredByInteractable) &
                   ~(1 << (int)LocalPlayerAvatar);

            AsyncOperationHandle<Material> op = Addressables.LoadAssetAsync<Material>(LoadMaterialAddress);
            LineMaterial = op.WaitForCompletion();
            asyncOperationLineMaterial = op;
            PointerAssets = new BasisPointerVisual.Shared();
        }

        private void Start()
        {
            Instance = this;

            _directTouch = new BasisDirectTouch();

            BasisLocalPlayer.AfterSimulateOnLate.AddAction(k_UpdatePriority, PollSystem);

            var devices = BasisDeviceManagement.Instance.AllInputDevices;
            devices.OnListAdded += OnInputChanged;
            devices.OnListItemRemoved += OnInputRemoved;

            var array = devices.ToArray();
            for (int i = 0; i < array.Length; i++)
            {
                BasisInput device = array[i];
                OnInputChanged(device);
            }
        }

        private void OnDestroy()
        {
            if (asyncOperationLineMaterial.IsValid())
            {
                asyncOperationLineMaterial.Release();
            }

            for (int i = 0; i < InteractInputs.Length; i++)
            {
                InteractInputs[i].pointer?.Destroy();
            }
            PointerAssets?.Release();
            PointerAssets = null;
            BasisPanelJoystickBind.Held(BasisBoneTrackedRole.LeftHand).GiveBack();
            BasisPanelJoystickBind.Held(BasisBoneTrackedRole.RightHand).GiveBack();

            _directTouch?.Shutdown();
            _directTouch = null;

            BasisLocalPlayer.AfterSimulateOnLate.RemoveAction(k_UpdatePriority, PollSystem);

            var devices = BasisDeviceManagement.Instance.AllInputDevices;
            devices.OnListAdded -= OnInputChanged;
            devices.OnListItemRemoved -= OnInputRemoved;
        }

        private void OnInputChanged(BasisInput input)
        {
            if (!input.HasRaycaster)
            {
                return;
            }

            // Guard against duplicate additions
            if (InteractInputs.Any(x => x.input.UniqueDeviceIdentifier == input.UniqueDeviceIdentifier))
            {
                return;
            }

            var interactInput = new BasisInteractInput
            {
                input = input,
                lastTarget = null,
                focus = new BasisTargetFocus(),
                pointer = new BasisInteractPointer(input, PointerAssets),
                squeezeTime = float.NegativeInfinity,
                gripPressTime = float.NegativeInfinity,
                triggerPressTime = float.NegativeInfinity,
            };

            var list = InteractInputs.ToList();
            list.Add(interactInput);
            InteractInputs = list.ToArray();
        }

        private void OnInputRemoved(BasisInput input)
        {
            // Always attempt removal regardless of current HasRaycaster state.
            // The raycaster state may have changed between when the input was added
            // and when it is being removed (e.g., OpenXR eye tracking detected late).
            RemoveInput(input.UniqueDeviceIdentifier);
        }
        // Ceiling on how much a larger target avatar may widen the pick radius.

        // Simulate after IK update
        [BurstCompile]
        private void PollSystem()
        {
            if (InteractInputs == null)
            {
                return;
            }

            int interactInputsCount = InteractInputs.Length;
            if (interactInputsCount == 0)
            {
                return;
            }
#if UNITY_EDITOR // just remove when you're profiling this
            UnityEngine.Profiling.Profiler.BeginSample("Interactable System");
#endif

            float now = Time.unscaledTime;

            for (int index = 0; index < interactInputsCount; index++)
            {
                BasisInteractInput interactInput = InteractInputs[index];
                if (interactInput.input == null)
                {
                    BasisDebug.LogWarning("Pickup input device unexpectedly null, input devices likely changed");
                    continue;
                }

                bool gripDown = interactInput.input.CurrentInputState.GripButton;
                bool gripPressedAgain = gripDown && !interactInput.wasGripDown;
                interactInput.wasGripDown = gripDown;

                bool triggerDown = interactInput.input.CurrentInputState.Trigger >= BasisTriggerPressure.TriggerDownThreshold;
                bool triggerPressedAgain = triggerDown && !interactInput.wasTriggerDown;
                interactInput.wasTriggerDown = triggerDown;
                bool desktopEye = IsDesktopCenterEye(interactInput.input);
                TrackPresses(ref interactInput, gripPressedAgain, triggerPressedAgain, now);

                if (BasisDeviceOffsetEditor.IsCapturing(interactInput.input) || !interactInput.input.PointerActive)
                {
                    interactInput.HasvalidRay = false;
                    if (interactInput.lastTarget != null && interactInput.lastTarget.IsHoveredBy(interactInput.input))
                    {
                        interactInput.lastTarget.OnHoverEnd(interactInput.input, false);
                    }
                    interactInput.focus.Clear();
                    InteractInputs[index] = interactInput;
                    continue;
                }

                bool holding = interactInput.lastTarget != null && interactInput.lastTarget.IsInteractingWith(interactInput.input);
                bool placing = interactInput.input.BasisPointRaycaster != null && interactInput.input.BasisPointRaycaster.BlocksOtherControl;
                interactInput.gripSpent = gripDown && (interactInput.gripSpent || (placing && !holding && !desktopEye));

                // After a grab-again drop, wait for grip release so the same press can't re-grab the pickup
                if (interactInput.suppressGrabUntilRelease)
                {
                    if (gripDown)
                    {
                        InteractInputs[index] = interactInput;
                        continue;
                    }
                    interactInput.suppressGrabUntilRelease = false;
                }

                // Auto-hold: pressing grab again drops the held pickup (VR only; desktop uses right-click)
                if (gripPressedAgain
                    && holding
                    && !placing
                    && interactInput.lastTarget.IsAutoHoldActive()
                    && !IsDesktopCenterEye(interactInput.input))
                {
                    interactInput.lastTarget.OnInteractEnd(interactInput.input);
                    if (interactInput.lastTarget.IsHoveredBy(interactInput.input))
                    {
                        interactInput.lastTarget.OnHoverEnd(interactInput.input, false);
                    }
                    interactInput.lastTarget = null;
                    interactInput.suppressGrabUntilRelease = true;
                    InteractInputs[index] = interactInput;
                    continue;
                }

                // Jiggle grabbing takes grip OR trigger. Grip stays behind the pickup chain below so
                // props keep winning it, but trigger is not the pickup button in VR, so it is tried
                // here instead — down in the chain a hand ray that merely crossed an interactable
                // would swallow a press that was meant for a chain. Desktop keeps both in the chain:
                // there the trigger IS the pickup button.
                bool pickupBlocked = (placing || BasisHandBlocks.IsBlocked(interactInput.input, BasisHandBlockKind.Pickup)) && !holding;
                if (!desktopEye && triggerPressedAgain && !pickupBlocked)
                {
                    BasisJiggleGrabDriver.TryBeginGrab(interactInput.input, true);
                }

                BasisHoverSphere hoverSphere = interactInput.input.hoverSphere;

                // Poll hover — radius rescaled per frame so avatar scale changes apply immediately
                hoverSphere.Radius = AvatarScaledRange(hoverRadius);
                hoverSphere.OnlySortClosest = OnlySortClosest;
                hoverSphere.PollSystem(interactInput.input.RaycastCoord.position);

                BasisInteractableObject hitInteractable = pickupBlocked ? null : SelectTarget(ref interactInput, hoverSphere, desktopEye, now);

                // The grip that turned what was being placed must not take hold of it once it is there. What the
                // trigger uses is hovered before it is pressed, what the grip takes already counts as pressed.
                if (interactInput.gripSpent && !holding && hitInteractable != null
                    && hitInteractable.IsInteractTriggered(interactInput.input) && !hitInteractable.IsHoveredBy(interactInput.input))
                {
                    hitInteractable = null;
                }

                if (hitInteractable != null)
                {
                    interactInput.HasvalidRay = true;
                    // NOTE: this will skip a frame of hover after stopping interact
                    UpdatePickupState(hitInteractable, ref interactInput, now);
                }
                // Direct grab detection: hand-proximity grab for VR hands
                else if (!pickupBlocked && TryDetectDirectGrab(interactInput, gripPressedAgain, out BasisInteractableObject grabTarget))
                {
                    HandleDirectGrab(grabTarget, ref interactInput);
                }
                // Jiggle grab on the pickup button: runs only when ray, hover and direct grab all
                // missed, and never touches lastTarget, so pickup priority and the interact state
                // machine hold. A trigger press in VR was already offered a grab above; if it took
                // one, the hand reads as busy here and this is a no-op.
                else if (!pickupBlocked && BasisJiggleGrabDriver.TryBeginGrab(interactInput.input,
                    desktopEye ? triggerPressedAgain : gripPressedAgain))
                {
                }
                // Hover missed entirely. Test for drop & clear hover
                else
                {
                    interactInput.HasvalidRay = false;
                    if (interactInput.lastTarget != null)
                    {
                        // Implementation could allow for hovering and holding of the same object, clear independently
                        // Drop logic: drop when not triggered, or when autohold drop is pressed
                        if (!interactInput.lastTarget.IsInteractTriggered(interactInput.input) && interactInput.lastTarget.IsInteractingWith(interactInput.input) && interactInput.lastTarget.ShouldReleaseAutoHold(interactInput.input))
                        {
                            interactInput.lastTarget.OnInteractEnd(interactInput.input);
                        }

                        if (interactInput.lastTarget.IsHoveredBy(interactInput.input))
                        {
                            interactInput.lastTarget.OnHoverEnd(interactInput.input, false);
                        }
                    }
                }

                bool lit = interactInput.lastTarget != null && interactInput.lastTarget.IsHoveredBy(interactInput.input);
                interactInput.focus.NoteLit(lit ? interactInput.lastTarget : null, interactInput.targetReach, now);

                // Write changes back
                InteractInputs[index] = interactInput;
            }

            // TODO: replace with UniqueCounterList
            // Iterate over all the inputs
            for (int index = 0; index < interactInputsCount; index++)
            {
                var input = InteractInputs[index];
                if (input.lastTarget == null || !input.lastTarget.RequiresUpdateLoop)
                {
                    continue;
                }
                // One update per target, not per input. Two inputs sharing a target (both hands on the same
                // pickup) drove its grab ease at double rate and fired its use events twice a frame.
                bool alreadyUpdated = false;
                for (int prior = 0; prior < index && !alreadyUpdated; prior++)
                {
                    alreadyUpdated = ReferenceEquals(InteractInputs[prior].lastTarget, input.lastTarget);
                }
                if (!alreadyUpdated)
                {
                    input.lastTarget.InputUpdate();
                }
            }

            BasisPanelJoystickBind.TickHeld();

            // Poll direct finger touch for VR UI
            _directTouch?.Poll(InteractInputs);

            for (int index = 0; index < interactInputsCount; index++)
            {
                DrawPointer(index);
            }

#if UNITY_EDITOR
            UnityEngine.Profiling.Profiler.EndSample();
#endif
        }

        /// <summary>Where this input meets its target.</summary>
        public static bool TryGetTargetPoint(BasisInput input, out Vector3 point)
        {
            BasisInteractInput[] inputs = Instance != null ? Instance.InteractInputs : null;
            for (int index = 0; inputs != null && index < inputs.Length; index++)
            {
                if (ReferenceEquals(inputs[index].input, input))
                {
                    point = inputs[index].targetPoint;
                    return true;
                }
            }
            point = default;
            return false;
        }

        /// <summary>The curve this input's motion is putting in its beam, or null.</summary>
        public static BasisGrabCurve CurveOf(BasisInput input)
        {
            if (Instance == null || input == null)
            {
                return null;
            }
            BasisInteractInput[] inputs = Instance.InteractInputs;
            for (int index = 0; index < inputs.Length; index++)
            {
                if (ReferenceEquals(inputs[index].input, input))
                {
                    return inputs[index].pointer?.Curve;
                }
            }
            return null;
        }

        private void DrawPointer(int index)
        {
            BasisInteractInput state = InteractInputs[index];
            if (state.input == null || state.pointer == null)
            {
                return;
            }

            if (state.input.BasisPointRaycaster != null)
            {
                state.pointer.Curve.Track(state.input.BasisPointRaycaster.ray, Time.deltaTime);
            }

            BasisInteractableObject target = state.lastTarget;
            if (target != null && target.IsHoveredBy(state.input))
            {
                target.OnAimedAt(state.targetPoint);
            }

            // Direct touch on this hand is about UI, not about what lies behind it
            if (_directTouch != null && _directTouch.IsDeviceTouching(state.input))
            {
                state.pointer.Hide();
                return;
            }

            state.pointer.Show(state, IsDesktopCenterEye(state.input), renderInteractLines);
        }

        /// <summary>
        /// Keeps the timing of the grab buttons: when a squeeze began, well before it counts as a
        /// press, and when each button last went down.
        /// </summary>
        private static void TrackPresses(ref BasisInteractInput interactInput, bool gripPressedAgain, bool triggerPressedAgain, float now)
        {
            BasisInputState state = interactInput.input.CurrentInputState;
            bool pressedAgain = gripPressedAgain || triggerPressedAgain;
            bool squeezing = state.GripButton || Mathf.Max(state.Trigger, state.SecondaryTrigger) > SqueezeStartThreshold;
            if (squeezing && (!interactInput.wasSqueezing || (pressedAgain && now - interactInput.squeezeTime > BasisTargetFocus.SqueezeWindow)))
            {
                interactInput.squeezeTime = now;
            }
            interactInput.wasSqueezing = squeezing;

            if (gripPressedAgain)
            {
                interactInput.gripPressTime = now;
            }
            if (triggerPressedAgain)
            {
                interactInput.triggerPressTime = now;
            }
            if (pressedAgain)
            {
                interactInput.pressSpent = false;
            }
        }

        /// <summary>Where a hand is and where it points, for one selection.</summary>
        private readonly struct AimQuery
        {
            public readonly Vector3 Origin;
            public readonly Vector3 Direction;
            public readonly Vector3 Hand;
            public readonly float ReachRadius;
            /// <summary>Only a tracked hand can ask for something by being near it. The desktop eye has to look at it.</summary>
            public readonly bool AimOnly;

            public AimQuery(Ray aim, Vector3 hand, float reachRadius, bool aimOnly)
            {
                Origin = aim.origin;
                Direction = aim.direction;
                Hand = hand;
                ReachRadius = reachRadius;
                AimOnly = aimOnly;
            }
        }

        /// <summary>
        /// Picks the interactable this input is asking for, out of everything the pointer ray hits,
        /// everything close to the ray and everything inside the proximity bubble, using
        /// <see cref="BasisInteractTargetPicker"/> for the rules and the hand's
        /// <see cref="BasisTargetFocus"/> to keep the choice steady.
        /// </summary>
        private BasisInteractableObject SelectTarget(ref BasisInteractInput interactInput, BasisHoverSphere hoverSphere, bool desktopEye, float now)
        {
            BasisInput input = interactInput.input;
            BasisPointRaycaster caster = input.BasisPointRaycaster;
            if (caster == null)
            {
                return null;
            }

            BasisInteractableObject incumbent = interactInput.lastTarget;
            bool held = incumbent != null && incumbent.IsInteractingWith(input);
            if (held && incumbent is BasisPickupInteractable)
            {
                return incumbent;
            }

            Ray aim = caster.ray;
            Vector3 handPosition = input.HasControl && input.Control != null
                ? input.Control.InteractionWorldData.position
                : aim.origin;
            AimQuery query = new AimQuery(aim, handPosition, AvatarScaledRange(hoverRadius), desktopEye);
            BasisTargetFocus focus = interactInput.focus;

            if (!held && !desktopEye && TryKeepSqueezeTarget(ref interactInput, query, now, out BasisInteractableObject kept))
            {
                return kept;
            }

            focus.Begin();

            bool hasDirect = TryFindRayTarget(interactInput, out BasisInteractableObject rayTarget, out Collider rayCollider, out Vector3 rayPoint)
                && Consider(focus, rayTarget, rayCollider, rayPoint, true, input, query, incumbent);

            int resultCount = hoverSphere.ResultCount;
            for (int index = 0; index < resultCount; index++)
            {
                Collider collider = hoverSphere.Results[index].collider;
                BasisInteractableObject owner = BasisInteractableObject.OwnerOfCollider(collider);
                if (owner == null || (hasDirect && ReferenceEquals(owner, rayTarget)))
                {
                    continue;
                }
                Consider(focus, owner, collider, default, false, input, query, incumbent);
            }

            if (!held && !hasDirect && CanSweep(input, caster))
            {
                SweepAim(focus, input, query, incumbent);
            }

            focus.Settle(Time.unscaledDeltaTime, desktopEye ? 0f : BasisTargetFocus.TrackedSettleTime);

            while (focus.TryPick(incumbent, now, out BasisInteractableObject target, out BasisInteractReach reach, out Vector3 point, out Vector3 center))
            {
                if (reach == BasisInteractReach.InHand
                    || (hasDirect && ReferenceEquals(target, rayTarget))
                    || (held && ReferenceEquals(target, incumbent))
                    || IsInSight(query.Origin, point)
                    || IsInSight(query.Origin, center))
                {
                    interactInput.targetReach = reach;
                    interactInput.targetPoint = point;
                    return target;
                }
                focus.Reject(target);
            }

            return null;
        }

        /// <summary>
        /// Squeezing swings the pointer before the press registers, so for the length of a squeeze the
        /// target that was steadily lit as it began stays the target, as long as the pointer is still
        /// roughly on it.
        /// </summary>
        private static bool TryKeepSqueezeTarget(ref BasisInteractInput interactInput, in AimQuery query, float now, out BasisInteractableObject target)
        {
            target = null;
            if (!interactInput.wasSqueezing || now - interactInput.squeezeTime > BasisTargetFocus.SqueezeWindow)
            {
                return false;
            }

            BasisInteractableObject steady = interactInput.focus.SteadyBefore(interactInput.squeezeTime);
            if (steady == null)
            {
                return false;
            }

            float grabRadius = AvatarScaledRange(steady.GrabRadius);
            Vector3 point = steady.GetClosestPoint(query.Hand);
            BasisInteractReach reach = BasisInteractTargetPicker.Classify(point, query.Origin, query.Direction, query.Hand,
                grabRadius, query.ReachRadius, BasisInteractTargetPicker.PressScale, out _);
            if (reach != BasisInteractReach.InHand)
            {
                Vector3 aimPoint = steady.GetClosestPoint(query.Origin);
                for (int pass = 0; pass < AimPointPasses; pass++)
                {
                    aimPoint = steady.GetClosestPoint(NearestOnAim(aimPoint, query));
                }
                BasisInteractReach aimReach = BasisInteractTargetPicker.Classify(aimPoint, query.Origin, query.Direction, query.Hand,
                    grabRadius, query.ReachRadius, BasisInteractTargetPicker.PressScale, out _);
                if (aimReach <= reach)
                {
                    reach = aimReach;
                    point = aimPoint;
                }
            }
            if (reach == BasisInteractReach.None || !IsUsable(steady, interactInput.input, interactInput.lastTarget))
            {
                return false;
            }

            interactInput.targetReach = reach;
            interactInput.targetPoint = point;
            target = steady;
            return true;
        }

        private const int AimPointPasses = 2;

        private static Vector3 NearestOnAim(Vector3 point, in AimQuery query)
        {
            return query.Origin + query.Direction * Mathf.Max(0f, Vector3.Dot(point - query.Origin, query.Direction));
        }

        /// <summary>The point on a collider that lies closest to the aim, rather than closest to the hand.</summary>
        private static Vector3 AimPoint(Collider collider, in AimQuery query)
        {
            Vector3 point = BasisInteractableObject.ClosestPointOn(collider, query.Origin);
            for (int pass = 0; pass < AimPointPasses; pass++)
            {
                point = BasisInteractableObject.ClosestPointOn(collider, NearestOnAim(point, query));
            }
            return point;
        }

        private static bool Consider(
            BasisTargetFocus focus,
            BasisInteractableObject candidate,
            Collider collider,
            Vector3 rayPoint,
            bool direct,
            BasisInput input,
            in AimQuery query,
            BasisInteractableObject incumbent)
        {
            float scale = ReferenceEquals(candidate, incumbent) ? BasisInteractTargetPicker.StickyScale : 1f;
            float grabRadius = AvatarScaledRange(candidate.GrabRadius);

            Vector3 point = BasisInteractableObject.ClosestPointOn(collider, query.Hand);
            BasisInteractReach reach = BasisInteractTargetPicker.Classify(
                point, query.Origin, query.Direction, query.Hand, grabRadius, query.ReachRadius, scale, out float score);

            if (reach != BasisInteractReach.InHand)
            {
                if (direct)
                {
                    reach = BasisInteractReach.Aimed;
                    point = rayPoint;
                }
                else
                {
                    Vector3 aimPoint = AimPoint(collider, query);
                    BasisInteractReach aimReach = BasisInteractTargetPicker.Classify(
                        aimPoint, query.Origin, query.Direction, query.Hand, grabRadius, query.ReachRadius, scale, out float aimScore);
                    if (aimReach < reach || (aimReach == reach && aimScore < score))
                    {
                        reach = aimReach;
                        score = aimScore;
                        point = aimPoint;
                    }
                }
            }

            if (query.AimOnly && reach == BasisInteractReach.Nearby)
            {
                return false;
            }

            if (reach == BasisInteractReach.None || !IsUsable(candidate, input, incumbent))
            {
                return false;
            }

            focus.Offer(candidate, reach, BasisInteractTargetPicker.Strength(reach, score, grabRadius, query.ReachRadius, direct), point, collider.bounds.center);
            return true;
        }

        private static bool IsUsable(BasisInteractableObject candidate, BasisInput input, BasisInteractableObject incumbent)
        {
            // The held target is exempt: while interacting its state blocks both CanHover and CanInteract,
            // and dropping it from the candidates would strand the interaction state machine.
            if (ReferenceEquals(candidate, incumbent)
                && (candidate.IsInteractingWith(input) || (candidate.IsHoveredBy(input) && HoverStillValid(candidate, input))))
            {
                return true;
            }
            return candidate.IsInfluencable(input);
        }

        private static bool CanSweep(BasisInput input, BasisPointRaycaster caster)
        {
            return !caster.BlocksOtherControl
                && !BasisHandBlocks.IsBlocked(input, BasisHandBlockKind.Raycast)
                && (input.BasisUIRaycast == null || !input.BasisUIRaycast.HadRaycastUITarget);
        }

        /// <summary>Offers what lies close to the pointer ray without being on it, past the proximity bubble.</summary>
        private static void SweepAim(BasisTargetFocus focus, BasisInput input, in AimQuery query, BasisInteractableObject incumbent)
        {
            float maxDistance = AvatarScaledRange(raycastDistance);
            float radius = BasisInteractTargetPicker.AimConeRadius(AvatarScaledRange(SweepConeDepth), query.ReachRadius, 1f);
            int hitCount = Physics.SphereCastNonAlloc(query.Origin, radius, query.Direction, _sweepHitBuffer, maxDistance, Mask, TriggerInteraction);
            for (int index = 0; index < hitCount; index++)
            {
                Collider collider = _sweepHitBuffer[index].collider;
                BasisInteractableObject owner = BasisInteractableObject.OwnerOfCollider(collider);
                if (owner != null && _sweepHitBuffer[index].distance <= owner.RayReach(maxDistance))
                {
                    Consider(focus, owner, collider, default, false, input, query, incumbent);
                }
            }
        }

        private static bool IsInSight(Vector3 from, Vector3 to)
        {
            Vector3 offset = to - from;
            float distance = offset.magnitude;
            float length = distance - AvatarScaledRange(SightSlack);
            if (length <= 0f)
            {
                return true;
            }
            int hitCount = Physics.RaycastNonAlloc(from, offset / distance, _sightHitBuffer, length, Mask, TriggerInteraction);
            for (int index = 0; index < hitCount; index++)
            {
                Collider collider = _sightHitBuffer[index].collider;
                if (collider != null && IsRayBlocker(collider))
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>
        /// Nearest interactable along the pointer ray. Geometry belonging to any interactable, and
        /// trigger volumes, are transparent — an unlisted child collider or a decorative trigger in
        /// front of a prop used to abort the search and make the prop ungrabbable. Solid non-interactable
        /// geometry and UI still block.
        /// </summary>
        private bool TryFindRayTarget(BasisInteractInput interactInput, out BasisInteractableObject target, out Collider targetCollider, out Vector3 point)
        {
            target = null;
            targetCollider = null;
            point = Vector3.zero;

            BasisPointRaycaster caster = interactInput.input.BasisPointRaycaster;
            if (caster == null || caster.BlocksOtherControl || BasisHandBlocks.IsBlocked(interactInput.input, BasisHandBlockKind.Raycast))
            {
                return false;
            }

            float maxDistance = AvatarScaledRange(raycastDistance);

            if (caster.FirstHit(out RaycastHit first, maxDistance) && first.collider != null)
            {
                BasisInteractableObject owner = BasisInteractableObject.OwnerOfCollider(first.collider);
                if (owner != null && first.distance <= owner.RayReach(maxDistance))
                {
                    target = owner;
                    targetCollider = first.collider;
                    point = first.point;
                    return true;
                }
                if (IsRayBlocker(first.collider))
                {
                    return false;
                }
            }

            RaycastHit[] hits = caster.PhysicHits;
            int hitCount = caster.PhysicHitCount;
            if (hits == null || hitCount <= 0)
            {
                return false;
            }

            float targetDistance = float.MaxValue;
            float blockerDistance = float.MaxValue;
            for (int index = 0; index < hitCount; index++)
            {
                RaycastHit hit = hits[index];
                Collider collider = hit.collider;
                if (collider == null)
                {
                    continue;
                }

                BasisInteractableObject owner = BasisInteractableObject.OwnerOfCollider(collider);
                if (owner != null)
                {
                    if (hit.distance < targetDistance && hit.distance <= owner.RayReach(maxDistance))
                    {
                        targetDistance = hit.distance;
                        target = owner;
                        targetCollider = collider;
                        point = hit.point;
                    }
                    continue;
                }

                if (hit.distance < blockerDistance && IsRayBlocker(collider))
                {
                    blockerDistance = hit.distance;
                }
            }

            if (target == null || targetDistance > blockerDistance)
            {
                target = null;
                return false;
            }
            return true;
        }

        private static bool IsRayBlocker(Collider collider)
        {
            int layer = collider.gameObject.layer;
            if (layer == OverlayUILayer || layer == HandHeldCameraUILayer)
            {
                return true;
            }
            if (collider.isTrigger)
            {
                return false;
            }
            return !BasisInteractableObject.BelongsToInteractable(collider);
        }
        /// <summary>
        /// Whether a press landed moments ago and has not been answered yet. Lets a grab that was a hair
        /// early, or a flick onto a prop that is not lit yet, still take it.
        /// </summary>
        private static bool HasPressWaiting(in BasisInteractInput interactInput, float now)
        {
            float pressTime = interactInput.input.CurrentInputState.GripButton ? interactInput.gripPressTime : interactInput.triggerPressTime;
            return !interactInput.pressSpent && now - pressTime <= BasisTargetFocus.EarlyPressWindow;
        }

        private void UpdatePickupState(BasisInteractableObject hitInteractable, ref BasisInteractInput interactInput, float now)
        {
            bool isSameTarget =
                interactInput.lastTarget != null &&
                interactInput.lastTarget.GetEntityId() == hitInteractable.GetEntityId();

            if (HasPressWaiting(interactInput, now)
                && hitInteractable.IsInteractTriggered(interactInput.input)
                && !(interactInput.lastTarget != null && interactInput.lastTarget.IsInteractingWith(interactInput.input)))
            {
                if (!hitInteractable.IsHoveredBy(interactInput.input) && hitInteractable.CanHover(interactInput.input))
                {
                    if (!isSameTarget && interactInput.lastTarget != null && interactInput.lastTarget.IsHoveredBy(interactInput.input))
                    {
                        interactInput.lastTarget.OnHoverEnd(interactInput.input, false);
                    }
                    hitInteractable.OnHoverStart(interactInput.input);
                    interactInput.lastTarget = hitInteractable;
                    isSameTarget = true;
                }
                interactInput.pressSpent = hitInteractable.IsHoveredBy(interactInput.input);
            }

            // -----------------------------
            // Different target than last time
            // -----------------------------
            if (!isSameTarget && interactInput.lastTarget != null)
            {
                // If we're holding the last target (trigger pressed)
                if (interactInput.lastTarget.IsInteractTriggered(interactInput.input))
                {
                    // Clear hover of last
                    if (interactInput.lastTarget.IsHoveredBy(interactInput.input))
                    {
                        interactInput.lastTarget.OnHoverEnd(interactInput.input, false);
                    }

                    bool shouldHold = hitInteractable.IsAutoHoldActive();

                    // Start interaction on new hit if allowed
                    if (hitInteractable.CanInteract(interactInput.input) &&
                        (!interactInput.lastTarget.IsInteractingWith(interactInput.input) || shouldHold))
                    {
                        BasisUserActivation.Note(hitInteractable);
                        hitInteractable.OnInteractStart(interactInput.input);
                        interactInput.lastTarget = hitInteractable;
                    }
                }
                else
                {
                    // Not pressing interact: clear states from last target (if needed), then consider hover on new target.
                    bool removeTarget = false;

                    bool lastTargetIsHeld = interactInput.lastTarget.IsInteractingWith(interactInput.input);
                    bool autoHoldDropped = !lastTargetIsHeld || interactInput.lastTarget.ShouldReleaseAutoHold(interactInput.input);

                    // If last target is interacting and we should drop, end interaction
                    if (interactInput.lastTarget.IsInteractingWith(interactInput.input) && autoHoldDropped)
                    {
                        interactInput.lastTarget.OnInteractEnd(interactInput.input);
                        removeTarget = true;
                    }

                    // End hover on last target (we're on a new target now)
                    if (interactInput.lastTarget.IsHoveredBy(interactInput.input))
                    {
                        interactInput.lastTarget.OnHoverEnd(interactInput.input, false);
                        removeTarget = true;
                    }

                    if (removeTarget)
                    {
                        interactInput.lastTarget = null;
                    }

                    // Try hovering new target (only if we’re allowed to start a hover)
                    if (autoHoldDropped && hitInteractable.CanHover(interactInput.input))
                    {
                        hitInteractable.OnHoverStart(interactInput.input);
                        interactInput.lastTarget = hitInteractable;
                    }
                }

                return;
            }

            // -----------------------------
            // Same target (or lastTarget is null)
            // -----------------------------
            if (hitInteractable.IsInteractTriggered(interactInput.input))
            {
                // If currently hovered, end hover before interaction
                if (hitInteractable.IsHoveredBy(interactInput.input))
                {
                    bool canInteractNow = hitInteractable.CanInteract(interactInput.input);
                    hitInteractable.OnHoverEnd(interactInput.input, canInteractNow);
                }

                bool shouldHold = hitInteractable.IsAutoHoldActive();

                if (hitInteractable.CanInteract(interactInput.input))
                {
                    if (!hitInteractable.IsInteractingWith(interactInput.input) || shouldHold)
                    {
                        BasisUserActivation.Note(hitInteractable);
                        hitInteractable.OnInteractStart(interactInput.input);
                        interactInput.lastTarget = hitInteractable;
                    }
                }

                return;
            }

            // Not interacting this frame
            bool autoHoldDroppedSameTarget = hitInteractable.ShouldReleaseAutoHold(interactInput.input);

            // End interaction if grip is confirmed released (with grace period
            // to prevent false drops during fast VR hand movement)
            if (hitInteractable.IsInteractingWith(interactInput.input) && autoHoldDroppedSameTarget)
            {
                hitInteractable.OnInteractEnd(interactInput.input);
            }

            // ✅ Key part: Hover maintenance vs hover start
            bool isHoveredNow = hitInteractable.IsHoveredBy(interactInput.input);

            if (isHoveredNow)
            {
                // Maintain hover only if still valid (range/UI/enabled/etc)
                if (!HoverStillValid(hitInteractable, interactInput.input))
                {
                    hitInteractable.OnHoverEnd(interactInput.input, false);

                    // If we’re not interacting (or auto-hold allows drop), clear lastTarget to avoid “sticky”
                    if (!hitInteractable.IsInteractingWith(interactInput.input) || autoHoldDroppedSameTarget)
                    {
                        interactInput.lastTarget = null;
                    }
                }
                else
                {
                    interactInput.lastTarget = hitInteractable;
                }
            }
            else
            {
                // Not currently hovered: only then use CanHover() to START hover
                if (hitInteractable.CanHover(interactInput.input))
                {
                    hitInteractable.OnHoverStart(interactInput.input);
                    interactInput.lastTarget = hitInteractable;
                }
                else
                {
                    // If we can’t hover and we’re not interacting, don’t keep lastTarget stuck
                    if (!hitInteractable.IsInteractingWith(interactInput.input) || autoHoldDroppedSameTarget)
                    {
                        interactInput.lastTarget = null;
                    }
                }
            }
        }

        /// <summary>
        /// Checks whether an existing hover should remain active.
        /// IMPORTANT: This is NOT the same as CanHover(), which is “can we start hovering?”
        /// </summary>
        private static bool HoverStillValid(BasisInteractableObject obj, BasisInput input)
        {
            if (!obj.InteractableEnabled) return false;
            if (obj.PointerClaimedByUI(input)) return false;
            if (!obj.Inputs.IsInputAdded(input)) return false;
            if (!input.TryGetRole(out BasisBoneTrackedRole role)) return false;
            if (!obj.Inputs.TryGetByRole(role, out BasisInputWrapper wrapper)) return false;

            // We only use this function to validate an EXISTING hover
            if (wrapper.GetState() != BasisInteractInputState.Hovering) return false;

            return obj.IsWithinRange(wrapper.BoneControl.InteractionWorldData.position, obj.InteractRange);
        }

        private void RemoveInput(string uid)
        {
            // Find the inputs to remove based on the UID
            BasisInteractInput[] inputs = InteractInputs
                .Where(x => x.input.UniqueDeviceIdentifier == uid)
                .ToArray();

            int length = inputs.Length;

            if (length > 1)
            {
                BasisDebug.LogError($"Interact Inputs has multiple inputs of the same UID {uid}. Please report this bug.");
            }

            if (length == 0)
            {
                // Not an error: the device may never have been a raycaster when it was
                // added (e.g., OpenXR headset whose eye tracking was detected after
                // the input was registered). See issue #389.
                return;
            }

            for (int i = 0; i < inputs.Length; i++)
            {
                var input = inputs[i];
                // Handle hover and interaction states
                if (input.lastTarget != null)
                {
                    if (input.lastTarget.IsHoveredBy(input.input))
                    {
                        input.lastTarget.OnHoverEnd(input.input, false);
                    }

                    if (input.lastTarget.IsInteractingWith(input.input))
                    {
                        input.lastTarget.OnInteractEnd(input.input);
                    }
                }
                input.pointer?.Destroy();
                // Manually resize the array
                InteractInputs = InteractInputs
                    .Where(x => x.input.UniqueDeviceIdentifier != input.input.UniqueDeviceIdentifier)
                    .ToArray();
            }
        }

        /// <summary>
        /// Attempts to find a directly grabbable interactable near the hand bone position.
        /// Only activates for hand inputs when grip is pressed.
        /// </summary>
        private bool TryDetectDirectGrab(BasisInteractInput interactInput, bool gripPressedAgain, out BasisInteractableObject grabTarget)
        {
            grabTarget = null;
            BasisInput input = interactInput.input;

            // Don't try to grab if already interacting with something
            if (interactInput.lastTarget != null && interactInput.lastTarget.IsInteractingWith(input))
                return false;

            // Require a fresh grip press: a grip still held from a drop must not re-grab (intentional grab only)
            if (!gripPressedAgain) return false;

            // Only for hand roles
            if (!input.TryGetRole(out BasisBoneTrackedRole role)) return false;
            if (role != BasisBoneTrackedRole.LeftHand && role != BasisBoneTrackedRole.RightHand) return false;

            // Get the hand bone world position
            if (!input.HasControl || input.Control == null) return false;
            Vector3 handPos = input.Control.InteractionWorldData.position;

            // Overlap sphere at hand position to find nearby colliders
            int hitCount = Physics.OverlapSphereNonAlloc(handPos, AvatarScaledRange(grabSearchRadius), _grabHitBuffer, Mask, TriggerInteraction);

            float closestDist = float.MaxValue;

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _grabHitBuffer[i];
                if (col == null) continue;

                BasisInteractableObject obj = BasisInteractableObject.OwnerOfCollider(col);
                if (obj == null) continue;

                // Check distance against object's specific grab radius
                float dist = Vector3.Distance(obj.GetClosestPoint(handPos), handPos);
                if (dist > AvatarScaledRange(obj.GrabRadius)) continue;

                // Check if object allows direct grab from this input
                if (!obj.CanDirectGrab(input)) continue;

                if (dist < closestDist)
                {
                    closestDist = dist;
                    grabTarget = obj;
                }
            }

            return grabTarget != null;
        }

        /// <summary>
        /// Executes a direct grab: transitions the interactable from Ignored → Hovering → Interacting in a single frame.
        /// </summary>
        private void HandleDirectGrab(BasisInteractableObject target, ref BasisInteractInput interactInput)
        {
            BasisInput input = interactInput.input;

            // Clean up any existing hover/interaction on the previous target
            if (interactInput.lastTarget != null && interactInput.lastTarget != target)
            {
                if (interactInput.lastTarget.IsHoveredBy(input))
                    interactInput.lastTarget.OnHoverEnd(input, false);
                if (interactInput.lastTarget.IsInteractingWith(input))
                    interactInput.lastTarget.OnInteractEnd(input);
            }

            // Only start hover if not already hovering (avoid redundant state transitions)
            if (!target.IsHoveredBy(input))
            {
                target.OnHoverStart(input);
            }
            // End hover with willInteract=true (keeps state at Hovering for OnInteractStart)
            target.OnHoverEnd(input, true);
            // Transition: Hovering → Interacting
            BasisUserActivation.Note(target);
            target.OnInteractStart(input);

            interactInput.lastTarget = target;
            interactInput.targetReach = BasisInteractReach.InHand;
            interactInput.targetPoint = target.GetClosestPoint(input.HasControl && input.Control != null ? input.Control.InteractionWorldData.position : input.RaycastCoord.position);
            interactInput.pressSpent = true;
            interactInput.HasvalidRay = true;
        }

        private const int HoverCircleSeg = 16;
        private const float HoverGizmoWidth = 0.004f;
        private static readonly Color HoverListColor = Color.magenta;
        private static readonly Color HoverTargetColor = Color.blue;
        private static readonly Color HoverSphereColor = Color.gray;

        private struct HoverGizmo
        {
            public int TargetLine;
            public int RingX;
            public int RingY;
            public int RingZ;
            public List<int> ListLines;
        }

        private static readonly Dictionary<BasisInput, HoverGizmo> _hoverGizmos = new Dictionary<BasisInput, HoverGizmo>();
        private static readonly HashSet<BasisInput> _hoverSeen = new HashSet<BasisInput>();
        private static readonly List<BasisInput> _hoverStale = new List<BasisInput>();
        [NoAutoStaticsCleanup] private static readonly Vector3[] _hoverRingBuf = new Vector3[HoverCircleSeg];
        private static bool _hoverHooked;

        public static void UpdateHoverGizmos(bool show)
        {
            EnsureHoverHook();

            if (!show || Instance == null || Instance.InteractInputs == null)
            {
                HoverShutdown();
                return;
            }

            _hoverSeen.Clear();
            BasisInteractInput[] devices = Instance.InteractInputs;
            int count = devices.Length;
            for (int index = 0; index < count; index++)
            {
                BasisInteractInput device = devices[index];
                if (device.input == null || device.input.hoverSphere == null)
                {
                    continue;
                }

                BasisInput input = device.input;
                _hoverSeen.Add(input);
                _hoverGizmos.TryGetValue(input, out HoverGizmo g);
                if (g.ListLines == null)
                {
                    g.ListLines = new List<int>();
                }

                Vector3 origin = input.RaycastCoord.position;

                int drawn = 0;
                int resultCount = input.hoverSphere.ResultCount;
                for (int r = 0; r < resultCount; r++)
                {
                    BasisHoverResult hit = input.hoverSphere.Results[r];
                    if (hit.collider == null || hit.distanceToCenter == float.NegativeInfinity)
                    {
                        continue;
                    }
                    if (BasisInteractableObject.OwnerOfCollider(hit.collider) == null)
                    {
                        continue;
                    }
                    int lineId = EnsureHoverListLine(g.ListLines, drawn);
                    BasisGizmoManager.UpdateLineGizmo(lineId, origin, hit.closestPointToCenter);
                    BasisGizmoManager.SetGizmoActive(lineId, true);
                    drawn++;
                }
                for (int i = drawn; i < g.ListLines.Count; i++)
                {
                    BasisGizmoManager.SetGizmoActive(g.ListLines[i], false);
                }

                if (device.lastTarget != null && device.lastTarget.IsHoveredBy(input))
                {
                    if (g.TargetLine <= 0)
                    {
                        BasisGizmoManager.CreateLineGizmo("HoverTarget", out g.TargetLine, origin, device.targetPoint, HoverGizmoWidth, HoverTargetColor);
                    }
                    else
                    {
                        BasisGizmoManager.UpdateLineGizmo(g.TargetLine, origin, device.targetPoint);
                        BasisGizmoManager.SetGizmoActive(g.TargetLine, true);
                    }
                }
                else if (g.TargetLine > 0)
                {
                    BasisGizmoManager.SetGizmoActive(g.TargetLine, false);
                }

                if (!IsDesktopCenterEye(input))
                {
                    UpdateHoverSphere(ref g, input.hoverSphere.WorldPosition, AvatarScaledRange(hoverRadius));
                }
                else
                {
                    SetHoverSphereActive(g, false);
                }

                _hoverGizmos[input] = g;
            }

            HoverPrune();
        }

        private static int EnsureHoverListLine(List<int> pool, int index)
        {
            while (pool.Count <= index)
            {
                BasisGizmoManager.CreateLineGizmo("HoverList", out int id, Vector3.zero, Vector3.zero, HoverGizmoWidth, HoverListColor);
                pool.Add(id);
            }
            return pool[index];
        }

        private static void UpdateHoverSphere(ref HoverGizmo g, Vector3 center, float radius)
        {
            bool create = g.RingX <= 0;

            FillRing(center, radius, Vector3.up, Vector3.forward);
            if (create)
            {
                BasisGizmoManager.CreateLineGizmo("HoverRingX", out g.RingX, _hoverRingBuf, HoverGizmoWidth, HoverSphereColor, loop: true);
            }
            else
            {
                BasisGizmoManager.UpdateLineGizmo(g.RingX, _hoverRingBuf);
                BasisGizmoManager.SetGizmoActive(g.RingX, true);
            }

            FillRing(center, radius, Vector3.right, Vector3.forward);
            if (create)
            {
                BasisGizmoManager.CreateLineGizmo("HoverRingY", out g.RingY, _hoverRingBuf, HoverGizmoWidth, HoverSphereColor, loop: true);
            }
            else
            {
                BasisGizmoManager.UpdateLineGizmo(g.RingY, _hoverRingBuf);
                BasisGizmoManager.SetGizmoActive(g.RingY, true);
            }

            FillRing(center, radius, Vector3.right, Vector3.up);
            if (create)
            {
                BasisGizmoManager.CreateLineGizmo("HoverRingZ", out g.RingZ, _hoverRingBuf, HoverGizmoWidth, HoverSphereColor, loop: true);
            }
            else
            {
                BasisGizmoManager.UpdateLineGizmo(g.RingZ, _hoverRingBuf);
                BasisGizmoManager.SetGizmoActive(g.RingZ, true);
            }
        }

        private static void FillRing(Vector3 center, float radius, Vector3 a, Vector3 b)
        {
            float step = Mathf.PI * 2f / HoverCircleSeg;
            for (int i = 0; i < HoverCircleSeg; i++)
            {
                float t = step * i;
                _hoverRingBuf[i] = center + (a * Mathf.Cos(t) + b * Mathf.Sin(t)) * radius;
            }
        }

        private static void SetHoverSphereActive(in HoverGizmo g, bool active)
        {
            if (g.RingX > 0) BasisGizmoManager.SetGizmoActive(g.RingX, active);
            if (g.RingY > 0) BasisGizmoManager.SetGizmoActive(g.RingY, active);
            if (g.RingZ > 0) BasisGizmoManager.SetGizmoActive(g.RingZ, active);
        }

        private static void HoverPrune()
        {
            if (_hoverGizmos.Count == _hoverSeen.Count)
            {
                return;
            }
            _hoverStale.Clear();
            foreach (KeyValuePair<BasisInput, HoverGizmo> kvp in _hoverGizmos)
            {
                if (!_hoverSeen.Contains(kvp.Key))
                {
                    _hoverStale.Add(kvp.Key);
                }
            }
            for (int i = 0; i < _hoverStale.Count; i++)
            {
                if (_hoverGizmos.TryGetValue(_hoverStale[i], out HoverGizmo g))
                {
                    DestroyHoverGizmo(g);
                    _hoverGizmos.Remove(_hoverStale[i]);
                }
            }
        }

        private static void HoverShutdown()
        {
            if (_hoverGizmos.Count == 0)
            {
                return;
            }
            foreach (KeyValuePair<BasisInput, HoverGizmo> kvp in _hoverGizmos)
            {
                DestroyHoverGizmo(kvp.Value);
            }
            _hoverGizmos.Clear();
        }

        private static void DestroyHoverGizmo(HoverGizmo g)
        {
            if (g.TargetLine > 0) BasisGizmoManager.DestroyGizmo(g.TargetLine);
            if (g.RingX > 0) BasisGizmoManager.DestroyGizmo(g.RingX);
            if (g.RingY > 0) BasisGizmoManager.DestroyGizmo(g.RingY);
            if (g.RingZ > 0) BasisGizmoManager.DestroyGizmo(g.RingZ);
            if (g.ListLines != null)
            {
                for (int i = 0; i < g.ListLines.Count; i++)
                {
                    BasisGizmoManager.DestroyGizmo(g.ListLines[i]);
                }
            }
        }

        private static void EnsureHoverHook()
        {
            if (_hoverHooked)
            {
                return;
            }
            BasisGizmoManager.OnUseGizmosChanged += OnHoverMasterToggleChanged;
            _hoverHooked = true;
        }

        // Master toggle going off destroys BasisGizmoManager's dictionaries, so our cached
        // IDs are stale — forget them so the next tick re-creates cleanly.
        private static void OnHoverMasterToggleChanged(bool state)
        {
            if (!state)
            {
                _hoverGizmos.Clear();
            }
        }

        public bool ForceSetInteracting(BasisInteractableObject interactableObject, BasisInput input)
        {
            if (input.TryGetRole(out BasisBoneTrackedRole role) && interactableObject.Inputs.ChangeStateByRole(role, BasisInteractInputState.Hovering))
            {
                for (int i = 0; i < InteractInputs.Length; i++)
                {
                    if (InteractInputs[i].IsInput(input))
                    {
                        BasisDebug.Log("Stole ownership, starting interact", BasisDebug.LogTag.Networking);
                        BasisUserActivation.Note(interactableObject);
                        interactableObject.OnInteractStart(input);
                        InteractInputs[i].lastTarget = interactableObject;
                    }
                }

                return true;
            }

            return false;
        }

        /// <summary>
        /// Drives a grab from code, as though the player had reached out and taken the object.
        /// Used by the spawn path to put a freshly spawned prop straight into a hand.
        /// </summary>
        /// <param name="target">The interactable to hand over.</param>
        /// <param name="input">The device that should end up holding it.</param>
        /// <returns><c>true</c> when the grab was started.</returns>
        public bool TryDirectGrab(BasisInteractableObject target, BasisInput input)
        {
            if (target == null || input == null || BasisHandBlocks.IsBlocked(input, BasisHandBlockKind.Pickup) || !target.CanDirectGrab(input))
            {
                return false;
            }

            for (int Index = 0; Index < InteractInputs.Length; Index++)
            {
                if (InteractInputs[Index].input == null || !InteractInputs[Index].IsInput(input))
                {
                    continue;
                }

                HandleDirectGrab(target, ref InteractInputs[Index]);
                return true;
            }

            return false;
        }

        public static bool IsDesktopCenterEye(BasisInput input)
        {
            return BasisDeviceManagement.IsUserInDesktop() &&
                   input.TryGetRole(out BasisBoneTrackedRole role) &&
                   role == BasisBoneTrackedRole.CenterEye;
        }
    }
}
