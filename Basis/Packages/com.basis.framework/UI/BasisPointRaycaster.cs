using Unity.Scripting.LifecycleManagement;
using Basis.BasisUI;
using Basis.Scripts.BasisSdk.Interactions;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.Drivers;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Basis.Scripts.UI
{
    [AutoStaticsCleanup]
    public partial class BasisPointRaycaster : BaseRaycaster
    {
        private const float MaxDistanceScaleThresholdMeters = 100f;
        public float MaxDistance = 120;
        public float EffectiveMaxDistance = 120;
        public bool UseWorldPosition = true;

        /// <summary>
        /// Modified externally by Eye Input
        /// </summary>
        public Vector2 ScreenPoint { get; set; }

        public Ray ray { get; private set; }
        public RaycastHit ClosestRayCastHit { get; private set; }
        public RaycastHit[] PhysicHits { get; private set; }
        private RaycastHit[] PhysicBackcastHits;
        public int PhysicHitCount { get; private set; }
        // Resolved once per UpdateRaycast — RaycastHit.collider/.gameObject.layer are re-resolving
        // getters the hit loops would otherwise read repeatedly (the backcast check was O(n^2)).
        private Collider[] _resolvedColliders;
        private int[] _resolvedLayers;
        public BasisInput BasisInput;

        [Header("Debug")]
        public bool EnableDebug = false;
        public List<GameObject> _DebugHitObjects;

        // Layer index, not a LayerMask
        private static int OverlayUILayer;
        private static int HandHeldCameraUILayer;
        public const string OverlayUI = "OverlayUI";
        public override Camera eventCamera => BasisLocalCameraDriver.Instance.Camera;

        // ---------------------------
        // Mode / Placement additions
        // ---------------------------

        public enum ControlMode
        {
            Normal,     // existing behavior (prefers OverlayUI)
            Placement   // placement-focused behavior (typically ignores OverlayUI and blocks other consumers)
        }

        [Header("Control Mode")]
        [SerializeField]
        private ControlMode _mode = ControlMode.Normal;
        public ControlMode Mode => _mode;

        /// <summary>
        /// When true, other interaction systems should not consume this raycaster this frame.
        /// (e.g. do not "click" or "grab" while placing)
        /// </summary>
        public bool BlocksOtherControl => _mode == ControlMode.Placement;

        /// <summary>
        /// The box being placed, worked out from this frame's ray.
        /// Consumers should read this instead of raw hits when in Placement mode.
        /// </summary>
        public struct PlacementResult
        {
            /// <summary>False until the first ray of a placement has been cast.</summary>
            public bool HasBox;
            /// <summary>Whether the box is on a surface. It floats along the ray when nothing is hit.</summary>
            public bool HasHit;
            public Ray Ray;
            public RaycastHit Hit;

            public Vector3 Center;
            public Quaternion Rotation;

            // Half size of the placement box in *local* space where local Y is "up"
            public Vector3 Extents;

            public bool OnWall;
            /// <summary>Which way the surface under the whole box faces.</summary>
            public Vector3 Normal;

            /// <summary>Where the ray meets the surface, or the middle of a floating box.</summary>
            public Vector3 Point => HasHit ? Hit.point : Center;
        }
        [System.NonSerialized]
        public PlacementResult CurrentPlacement;

        /// <summary>Degrees the player has turned the box away from facing them.</summary>
        [System.NonSerialized]
        public float PlacementTurn;
        /// <summary>Whether the box leans with the ground or ceiling it is on. Upright otherwise.</summary>
        [System.NonSerialized]
        public bool PlacementLeansWithGround;
        /// <summary>Whether the base of the box is on the wall it is held to. Its back is otherwise.</summary>
        [System.NonSerialized]
        public bool PlacementStandsOnWall;

        private const float PlacementAirDistance = 3f;
        private const float PlacementAirClearance = 1f;
        private const float PlacementNarrowest = 0.1f;

        private readonly BasisPlacementSurface _placementSurface = new BasisPlacementSurface();
        private Vector3 _placementExtents;
        private bool _leavingPlacement;

        /// <summary>
        /// Enter placement mode and define the placement bounds half extents.
        /// Example half extents: (0.5, 0.1, 0.5) for a 1m x 0.2m x 1m footprint.
        /// </summary>
        public void EnterPlacementMode(Vector3 halfExtents)
        {
            _mode = ControlMode.Placement;
            _leavingPlacement = false;
            _placementExtents = halfExtents;
            PlacementTurn = 0f;
            PlacementLeansWithGround = true;
            PlacementStandsOnWall = false;
            CurrentPlacement = default;
            _placementSurface.Reset();
        }

        /// <summary>
        /// Leaves placement mode. While the trigger is still down other consumers stay blocked, so that the press
        /// that placed something does not also use what is behind it.
        /// </summary>
        public void ExitPlacementMode()
        {
            CurrentPlacement = default;
            _leavingPlacement = _mode == ControlMode.Placement && TriggerHeld;
            if (!_leavingPlacement)
            {
                _mode = ControlMode.Normal;
            }
        }

        private bool TriggerHeld => BasisInput != null && BasisInput.CurrentInputState.Trigger > BasisTriggerPressure.TriggerUpThreshold;

        /// <summary>
        /// Optional: direct setter if you prefer driving mode externally.
        /// </summary>
        public void SetMode(ControlMode mode)
        {
            if (_mode == mode)
            {
                return;
            }

            _mode = mode;
            _leavingPlacement = false;

            if (_mode != ControlMode.Placement)
            {
                CurrentPlacement = default;
            }
        }
        public void Initialize(BasisInput basisInput)
        {
            OverlayUILayer = LayerMask.NameToLayer(OverlayUI);
            HandHeldCameraUILayer = BasisLayerMapper.HandHeldCameraUILayer;
            BasisInput = basisInput;
            PhysicHits = new RaycastHit[BasisPlayerInteract.k_MaxPhysicHitCount];
            PhysicBackcastHits = new RaycastHit[4]; // We don't need as many backcast hits.
            RefreshEffectiveMaxDistance();
            BasisLocalPlayer.OnPlayersHeightChangedNextFrame -= OnPlayersHeightChangedNextFrame;
            BasisLocalPlayer.OnPlayersHeightChangedNextFrame += OnPlayersHeightChangedNextFrame;
            _resolvedColliders = new Collider[BasisPlayerInteract.k_MaxPhysicHitCount];
            _resolvedLayers = new int[BasisPlayerInteract.k_MaxPhysicHitCount];

            // Create the ray with the adjusted starting position and direction
            UpdateRay();
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            BasisLocalPlayer.OnPlayersHeightChangedNextFrame -= OnPlayersHeightChangedNextFrame;
        }

        private void OnPlayersHeightChangedNextFrame(BasisHeightDriver.HeightModeChange _)
        {
            RefreshEffectiveMaxDistance();
        }

        private void RefreshEffectiveMaxDistance()
        {
            EffectiveMaxDistance = MaxDistance + Mathf.Max(0f, BasisHeightDriver.ScaledAvatarEyeHeight - MaxDistanceScaleThresholdMeters);
        }

        public void UpdateRay()
        {
            ray = GetUpdatedRay();
        }

        public Ray GetUpdatedRay()
        {
            if (UseWorldPosition)
            {
                return new Ray(BasisInput.RaycastCoord.position, SmoothDirection(BasisInput.RaycastCoord.rotation * Vector3.forward));
            }
            ResetSmoothing();
            var Camera = BasisLocalCameraDriver.Instance.Camera;
            return Camera.ScreenPointToRay(ScreenPoint, Camera.stereoActiveEye);
        }

        /// <summary>
        /// Run after Input control apply, before `AfterControlApply` alloc free,
        /// uses camera raycasting when required of it.
        /// </summary>
        public void UpdateRaycast()
        {
            if (_leavingPlacement && !TriggerHeld)
            {
                _leavingPlacement = false;
                _mode = ControlMode.Normal;
            }
            UpdateRay();
            ray = SteadyRay(ray);
            CastRay();
        }

        private void CastRay()
        {
            BasisPhysicsSyncGate.FlushIfDirty();

            PhysicHitCount = Physics.RaycastNonAlloc(
                ray,
                PhysicHits,
                EffectiveMaxDistance,
                BasisPlayerInteract.Mask,
                BasisPlayerInteract.TriggerInteraction);

            for (int i = 0; i < PhysicHitCount; i++)
            {
                Collider c = PhysicHits[i].collider;
                _resolvedColliders[i] = c;
                _resolvedLayers[i] = c != null ? c.gameObject.layer : -1;
            }

            // Branch per mode
            if (_mode == ControlMode.Placement)
            {
                if (!_leavingPlacement)
                {
                    UpdatePlacementFromHits();
                }
                if (EnableDebug)
                {
                    UpdateDebug();
                }

                return;
            }

            // Normal mode: keep your existing OverlayUI-preferred best hit
            UpdateClosestHitPreferOverlayUI();

            // One last thing: Cast backwards just in case the origin of the ray was inside a collider.
            DoBackcastFixup();

            if (EnableDebug)
            {
                UpdateDebug();
            }
        }
        private void UpdateClosestHitPreferOverlayUI()
        {
            if (PhysicHitCount == 0)
            {
                ClosestRayCastHit = new RaycastHit();
                return;
            }

            // Select best hit:
            // 1. Prefer OverlayUI layer (closest among those)
            // 2. If none on OverlayUI, choose closest by distance
            int bestIndex = -1;
            bool foundOverlay = false;
            float bestDistance = float.PositiveInfinity;

            for (int i = 0; i < PhysicHitCount; i++)
            {
                if (_resolvedColliders[i] == null)
                    continue;

                bool isOverlay = _resolvedLayers[i] == OverlayUILayer || _resolvedLayers[i] == HandHeldCameraUILayer;
                float distance = PhysicHits[i].distance;

                if (isOverlay)
                {
                    if (!foundOverlay || distance < bestDistance)
                    {
                        foundOverlay = true;
                        bestIndex = i;
                        bestDistance = distance;
                    }
                }
                else if (!foundOverlay)
                {
                    // Only consider non-overlay hits if we haven't found any overlay yet
                    if (distance < bestDistance)
                    {
                        bestIndex = i;
                        bestDistance = distance;
                    }
                }
            }

            if (bestIndex >= 0)
            {
                ClosestRayCastHit = PhysicHits[bestIndex];

                // Keep "primary" hit at index 0; swap the resolved arrays alongside to stay in sync.
                if (bestIndex != 0)
                {
                    (PhysicHits[0], PhysicHits[bestIndex]) = (PhysicHits[bestIndex], PhysicHits[0]);
                    (_resolvedColliders[0], _resolvedColliders[bestIndex]) = (_resolvedColliders[bestIndex], _resolvedColliders[0]);
                    (_resolvedLayers[0], _resolvedLayers[bestIndex]) = (_resolvedLayers[bestIndex], _resolvedLayers[0]);
                }
            }
            else
            {
                // No valid collider hits found
                ClosestRayCastHit = new RaycastHit();
            }
        }

        private void DoBackcastFixup()
        {
            float backcastDistance = ClosestRayCastHit.distance > 0 ? ClosestRayCastHit.distance : EffectiveMaxDistance;
            Ray backcastRay = new Ray(ray.origin + ray.direction * backcastDistance, -ray.direction);

            int backcastHitCount = Physics.RaycastNonAlloc(
                backcastRay,
                PhysicBackcastHits,
                backcastDistance,
                BasisPlayerInteract.Mask,
                BasisPlayerInteract.TriggerInteraction);

            // Only colliders the forward raycast missed (origin-inside-collider case)
            // should override the choice already made by UpdateClosestHitPreferOverlayUI.
            // Skipping forward-known colliders preserves the OverlayUI preference when
            // a non-overlay collider (e.g. a pickup) sits between the origin and the menu.
            float bestBackcastDistance = 0.0f;
            for (int i = 0; i < backcastHitCount; i++)
            {
                RaycastHit hit = PhysicBackcastHits[i];
                Collider c = hit.collider;
                if (c == null)
                    continue;
                if (ColliderInForwardHits(c))
                    continue;
                if (hit.distance > bestBackcastDistance)
                {
                    bestBackcastDistance = hit.distance;
                    ClosestRayCastHit = hit;
                }
            }
        }

        private bool ColliderInForwardHits(Collider collider)
        {
            for (int i = 0; i < PhysicHitCount; i++)
            {
                if (_resolvedColliders[i] == collider)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Placement-focused: pick best placement hit (typically ignoring OverlayUI),
        /// then compute the box that sits on it, or floats along the ray when there is none.
        /// </summary>
        private void UpdatePlacementFromHits()
        {
            // Choose best placement hit: closest NON-OverlayUI
            RaycastHit best = default;
            bool has = false;
            float bestDist = float.PositiveInfinity;

            for (int i = 0; i < PhysicHitCount; i++)
            {
                var hit = PhysicHits[i];
                if (_resolvedColliders[i] == null || _resolvedColliders[i].isTrigger)
                    continue;

                // Placement should usually ignore UI. If you want UI placement, remove this.
                int hitLayer = _resolvedLayers[i];
                if (hitLayer == OverlayUILayer || hitLayer == HandHeldCameraUILayer)
                    continue;

                if (hit.distance < bestDist)
                {
                    bestDist = hit.distance;
                    best = hit;
                    has = true;
                }
            }

            float airDistance = Mathf.Max(BasisPlayerInteract.AvatarScaledRange(PlacementAirDistance), _placementExtents.magnitude + BasisPlayerInteract.AvatarScaledRange(PlacementAirClearance));
            Vector3 aimUp = BasisInput.RaycastCoord.rotation * Vector3.up;
            Vector3 point = has ? best.point : ray.GetPoint(airDistance);
            if (has)
            {
                AimBox(point, _placementSurface.Normal.sqrMagnitude > 0f ? _placementSurface.Normal : best.normal, aimUp, out _, out _, out Quaternion last);
                int mask = BasisPlayerInteract.Mask & ~((1 << OverlayUILayer) | (1 << HandHeldCameraUILayer));
                _placementSurface.Measure(point, best.normal, last, _placementExtents, BasisPlayerInteract.AvatarScaledRange(PlacementNarrowest), mask, Time.deltaTime);
                point += _placementSurface.Normal * _placementSurface.Lift;
            }
            else
            {
                _placementSurface.Reset();
            }
            AimBox(point, _placementSurface.Normal, aimUp, out bool onWall, out Vector3 center, out Quaternion rotation);

            CurrentPlacement = new PlacementResult
            {
                HasBox = true,
                HasHit = has,
                Ray = ray,
                Hit = best,
                Center = center,
                Rotation = rotation,
                Extents = _placementExtents,
                OnWall = onWall,
                Normal = _placementSurface.Normal
            };
        }

        private void AimBox(Vector3 point, Vector3 normal, Vector3 aimUp, out bool onWall, out Vector3 center, out Quaternion rotation)
        {
            onWall = PropSpawnPlacement.IsWall(normal, CurrentPlacement.OnWall);
            PropSpawnPlacement.ComputeAimedBox(ray.direction, aimUp, point, normal, onWall, _placementExtents, PlacementTurn, onWall ? PlacementStandsOnWall : PlacementLeansWithGround, out center, out rotation);
        }

        // Get a span of valid hits (still sorted by original Physics order,
        // but index 0 is now the "best" hit according to normal mode rule).
        public RaycastHit[] GetHits()
        {
            return PhysicHits[..PhysicHitCount];
        }

        /// <summary>
        /// Gets the closest raycast hit up to maxDistance,
        /// with OverlayUI layer overriding if present.
        /// In Placement mode this returns false to "block other data".
        /// Use TryGetPlacement instead.
        /// </summary>
        public bool FirstHit(out RaycastHit hitInfo, float maxDistance = float.PositiveInfinity)
        {
            hitInfo = default;

            // Hard block interaction consumers during placement
            if (_mode == ControlMode.Placement)
                return false;

            if (ClosestRayCastHit.collider == null)
                return false;

            if (ClosestRayCastHit.distance > maxDistance)
                return false;

            hitInfo = ClosestRayCastHit;
            return true;
        }

        /// <summary>
        /// Access placement data when in Placement mode.
        /// </summary>
        public bool TryGetPlacement(out PlacementResult placement)
        {
            placement = CurrentPlacement;
            return _mode == ControlMode.Placement && placement.HasBox;
        }

        private void UpdateDebug()
        {
            _DebugHitObjects = PhysicHits[..PhysicHitCount]
                .Select(x => x.collider != null ? x.collider.gameObject : null)
                .ToList();
        }

        public override void Raycast(PointerEventData eventData, List<RaycastResult> resultAppendList)
        {
        }
    }
}
