using Unity.Scripting.LifecycleManagement;
using System;
using System.Threading.Tasks;
using Basis.BasisUI.Styling;
using Basis.Scripts.BasisSdk.Highlight;
using Basis.Scripts.BasisSdk.Interactions;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Common;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.Drivers;
using Basis.Scripts.TransformBinders.BoneControl;
using Basis.Scripts.UI;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace Basis.BasisUI
{
    /// <summary>
    /// Used by the LibraryProvider.cs when a item is desired to spawn with a raycast placement
    /// </summary>
    [AutoStaticsCleanup]
    public static partial class PlacementManager
    {

        #region CalculateLocalRenderBounds, TransformBoundsAABB

        /// <summary>
        /// Calculates bounds of all child renderers in PARENT LOCAL SPACE (pivot-relative).
        /// This is stable even if the object is moved/rotated in the world before measuring.
        /// </summary>
        public static Bounds CalculateLocalRenderBounds(GameObject parent)
        {
            var renderers = parent.GetComponentsInChildren<Renderer>(true);
            var rects = parent.GetComponentsInChildren<RectTransform>(true);
            if ((renderers == null || renderers.Length == 0) && (rects == null || rects.Length == 0))
                return new Bounds(Vector3.zero, Vector3.zero);

            Matrix4x4 parentWorldToLocal = parent.transform.worldToLocalMatrix;

            bool hasAny = false;
            Bounds accum = default;

            foreach (var r in renderers)
            {
                if (r == null) continue;

                Bounds srcLocal;

                if (r is SkinnedMeshRenderer smr)
                {
                    // In smr local space
                    srcLocal = smr.localBounds;
                }
                else if (r is MeshRenderer mr)
                {
                    var mf = mr.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;

                    // In mesh local space (same as MeshFilter transform local space)
                    srcLocal = mf.sharedMesh.bounds;
                }
                else
                {
                    continue; // ignore other renderer types for now
                }

                // Map from renderer local -> world -> parent local
                Matrix4x4 toParentLocal = parentWorldToLocal * r.transform.localToWorldMatrix;

                // Transform bounds center and extents to new AABB in parent local space
                Bounds transformed = TransformBoundsAABB(srcLocal, toParentLocal);

                if (!hasAny)
                {
                    accum = transformed;
                    hasAny = true;
                }
                else
                {
                    accum.Encapsulate(transformed.min);
                    accum.Encapsulate(transformed.max);
                }
            }

            Vector3[] corners = new Vector3[4];
            foreach (var rect in rects)
            {
                if (rect == null) continue;
                rect.GetWorldCorners(corners);
                for (int i = 0; i < 4; i++)
                {
                    Vector3 corner = parentWorldToLocal.MultiplyPoint3x4(corners[i]);
                    if (!hasAny)
                    {
                        accum = new Bounds(corner, Vector3.zero);
                        hasAny = true;
                    }
                    else
                    {
                        accum.Encapsulate(corner);
                    }
                }
            }

            if (!hasAny)
                return new Bounds(Vector3.zero, Vector3.zero);

            if (accum.extents == Vector3.zero)
                accum = new Bounds(accum.center, new Vector3(0.1f, 0.1f, 0.1f));

            return accum;
        }

        private static Bounds TransformBoundsAABB(Bounds b, Matrix4x4 m)
        {
            // Standard affine bounds transform:
            Vector3 c = m.MultiplyPoint3x4(b.center);

            Vector3 ex = m.MultiplyVector(new Vector3(b.extents.x, 0f, 0f));
            Vector3 ey = m.MultiplyVector(new Vector3(0f, b.extents.y, 0f));
            Vector3 ez = m.MultiplyVector(new Vector3(0f, 0f, b.extents.z));

            Vector3 e = new Vector3(
                Mathf.Abs(ex.x) + Mathf.Abs(ey.x) + Mathf.Abs(ez.x),
                Mathf.Abs(ex.y) + Mathf.Abs(ey.y) + Mathf.Abs(ez.y),
                Mathf.Abs(ex.z) + Mathf.Abs(ey.z) + Mathf.Abs(ez.z)
            );

            return new Bounds(c, e * 2f);
        }

        #endregion

        public static string SpawnOutlineAddress = "Packages/com.basis.sdk/Prefabs/SpawnOutline.prefab";

        private static readonly int BoxColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int BoxFrontId = Shader.PropertyToID("_Front");
        private static readonly int BoxArrowId = Shader.PropertyToID("_Arrow");

        private const float MinOutlineWorldSize = 0.04f;

        private static GameObject _outlinePrefab;

        private static Vector3 ClampOutlineScale(Vector3 scale)
        {
            return new Vector3(
                Mathf.Max(Mathf.Abs(scale.x), MinOutlineWorldSize),
                Mathf.Max(Mathf.Abs(scale.y), MinOutlineWorldSize),
                Mathf.Max(Mathf.Abs(scale.z), MinOutlineWorldSize));
        }

        private static GameObject CreateOutline(string name, float front, float arrow)
        {
            if (_outlinePrefab == null)
            {
                _outlinePrefab = Addressables.LoadAssetAsync<GameObject>(SpawnOutlineAddress).WaitForCompletion();
            }
            GameObject outline = GameObject.Instantiate(_outlinePrefab, BasisDeviceManagement.Instance.transform);
            outline.name = name;
            if (outline.TryGetComponent(out Renderer renderer))
            {
                MaterialPropertyBlock block = new MaterialPropertyBlock();
                block.SetColor(BoxColorId, BasisHighlightAccent.Current);
                block.SetFloat(BoxFrontId, front);
                block.SetFloat(BoxArrowId, arrow);
                renderer.SetPropertyBlock(block);
            }
            return outline;
        }

        #region PLACEMENT

        /// <summary>After the pointers have cast their rays, the desktop one casts at 100.</summary>
        private const int PlacementPriority = 101, StickPriority = 102;
        private const float WheelDegrees = 15f;
        private const float StickDegreesPerSecond = 150f;
        private const float TurnEaseSeconds = 0.05f;
        private const float ArrowShare = 0.4f, SmallestArrow = 0.06f, LargestArrow = 0.4f, ArrowThickness = 0.002f;

        public static BasisInput PlacementInput;
        private static GameObject _box;
        private static GameObject _arrow;
        private static BasisPointerVisual _beam;
        private static BasisLocks.LockContext _stickLock;
        private static BasisInput _stickInput;

        private static TaskCompletionSource<(Vector3 pos, Quaternion rot, Vector3 scale)> _tcs;
        private static Vector3 _localBoundsCenter;
        private static bool _onDesktop;
        private static bool _hasFront;
        private static float _turnGoal;

        private static bool _triggerReady;
        private static bool _cancelReady;
        private static bool _cancelDown;
        private static bool _tiltDown;

        /// <summary>
        /// Lets the player put a box of this size somewhere. The task is cancelled when they change their mind.
        /// </summary>
        /// <param name="hasFront">False for things that look the same from every side, which cannot be turned.</param>
        public static Task<(Vector3 pos, Quaternion rot, Vector3 scale)> BeginPlacement(
            BasisInput input,
            Vector3 halfExtents,
            Vector3 localBoundsCenter,
            bool hasFront = true)
        {
            if (input == null) throw new ArgumentNullException(nameof(input));
            if (input.BasisPointRaycaster == null)
            {
                throw new InvalidOperationException("Cannot begin placement: the input device has no active BasisPointRaycaster.");
            }

            CancelPlacement();

            PlacementInput = input;
            _localBoundsCenter = localBoundsCenter;
            _hasFront = hasFront;
            _onDesktop = BasisPlayerInteract.IsDesktopCenterEye(input);
            _turnGoal = 0f;

            // What is still held from the menu does not count as a press here.
            BasisInputState state = input.CurrentInputState;
            _triggerReady = !BasisUIRaycastProcess.IsTriggerDown(input, false);
            _cancelReady = !CancelHeld(state);
            _cancelDown = false;
            _tiltDown = true;

            _tcs = new TaskCompletionSource<(Vector3, Quaternion, Vector3)>(TaskCreationOptions.RunContinuationsAsynchronously);
            try
            {
                input.BasisPointRaycaster.EnterPlacementMode(halfExtents);
                if (hasFront && !_onDesktop)
                {
                    input.TakeStickClick();
                }
                BasisPlacementHint.Show(input, _onDesktop, hasFront);
                BasisLocalPlayer.AfterSimulateOnRender.AddAction(PlacementPriority, DrivePlacement);
            }
            catch
            {
                CancelPlacement();
                throw;
            }
            return _tcs.Task;
        }

        public static bool IsPlacingWith(BasisInput input) => PlacementInput != null && PlacementInput == input;

        public static bool IsPlacingWith(BasisBoneTrackedRole hand) => PlacementInput != null && PlacementInput.TryGetRole(out BasisBoneTrackedRole role) && role == hand;

        /// <summary>False when nothing was being placed.</summary>
        public static bool CancelPlacement()
        {
            if (_tcs == null)
            {
                return false;
            }
            TaskCompletionSource<(Vector3, Quaternion, Vector3)> placing = _tcs;
            StopPlacement();
            placing.TrySetCanceled();
            return true;
        }

        private static void StopPlacement()
        {
            _tcs = null;
            BasisLocalPlayer.AfterSimulateOnRender.RemoveAction(PlacementPriority, DrivePlacement);
            if (PlacementInput != null && PlacementInput.BasisPointRaycaster != null)
            {
                PlacementInput.BasisPointRaycaster.ExitPlacementMode();
            }
            PlacementInput = null;
            _beam?.Hide();
            BasisPlacementHint.Hide();
            if (_box != null)
            {
                GameObject.Destroy(_box);
            }
            if (_arrow != null)
            {
                GameObject.Destroy(_arrow);
            }
            _box = _arrow = null;
        }

        private static bool CancelHeld(BasisInputState state)
        {
            return _onDesktop ? state.SecondaryTrigger >= BasisTriggerPressure.TriggerDownThreshold : state.SecondaryButtonGetState;
        }

        private static void DrivePlacement()
        {
            try
            {
                StepPlacement();
            }
            catch (Exception ex)
            {
                BasisDebug.LogError(ex);
                CancelPlacement();
            }
        }

        private static void StepPlacement()
        {
            if (PlacementInput == null || PlacementInput.BasisPointRaycaster == null || BasisMainMenu.Instance != null)
            {
                CancelPlacement();
                return;
            }

            BasisInputState state = PlacementInput.CurrentInputState;
            BasisPointRaycaster caster = PlacementInput.BasisPointRaycaster;

            // On release, so that the same press does not also open the menu or drop what is held.
            if (CancelHeld(state))
            {
                _cancelDown = _cancelReady;
            }
            else if (_cancelDown)
            {
                CancelPlacement();
                return;
            }
            else
            {
                _cancelReady = true;
            }

            if (_hasFront)
            {
                TurnBox(state, caster);
            }

            if (!caster.TryGetPlacement(out BasisPointRaycaster.PlacementResult placement))
            {
                return;
            }

            if (_hasFront)
            {
                TiltBox(state, caster, placement);
            }

            if (!_triggerReady)
            {
                _triggerReady = !BasisUIRaycastProcess.IsTriggerDown(PlacementInput, true);
            }
            else if (state.Trigger >= BasisTriggerPressure.TriggerDownThreshold)
            {
                Place(placement);
                return;
            }

            DrawBox(placement);
            DrawBeam(placement);
            BasisPlacementHint.Tick(PlacementInput);
        }

        private static void TurnBox(BasisInputState state, BasisPointRaycaster caster)
        {
            if (_onDesktop)
            {
                _turnGoal += Mathf.Clamp(state.Secondary2DAxisRaw.y, -1f, 1f) * WheelDegrees;
            }
            else if (state.GripButton)
            {
                TakeStick();
                _turnGoal -= state.Primary2DAxisButterfly.x * StickDegreesPerSecond * Time.deltaTime;
            }
            bool there = UiLook.ReducedMotion || Mathf.Abs(_turnGoal - caster.PlacementTurn) < 0.05f;
            caster.PlacementTurn = there ? _turnGoal : Mathf.Lerp(caster.PlacementTurn, _turnGoal, 1f - Mathf.Exp(-Time.deltaTime / TurnEaseSeconds));
        }

        /// <summary>The stick of the placing hand moves the player unless the grip is held.</summary>
        private static void TakeStick()
        {
            if (_stickLock != null || !PlacementInput.TryGetRole(out BasisBoneTrackedRole hand))
            {
                return;
            }
            _stickInput = PlacementInput;
            _stickLock = BasisLocks.GetContext(hand == BasisBoneTrackedRole.LeftHand ? BasisLocks.LeftThumbstick : BasisLocks.RightThumbstick);
            _stickLock.Add(nameof(PlacementManager));
            BasisLocalPlayer.AfterSimulateOnRender.AddAction(StickPriority, GiveStickBack);
        }

        /// <summary>Not before the stick rests, a push that was meant for the box would move the player.</summary>
        private static void GiveStickBack()
        {
            if (_stickInput != null && ((IsPlacingWith(_stickInput) && _stickInput.CurrentInputState.GripButton) || _stickInput.CurrentInputState.Primary2DAxisDeadZoned != Vector2.zero))
            {
                return;
            }
            BasisLocalPlayer.AfterSimulateOnRender.RemoveAction(StickPriority, GiveStickBack);
            _stickLock.Remove(nameof(PlacementManager));
            _stickLock = null;
            _stickInput = null;
        }

        private static void TiltBox(BasisInputState state, BasisPointRaycaster caster, in BasisPointRaycaster.PlacementResult placement)
        {
            if (!_onDesktop)
            {
                PlacementInput.TakeStickClick();
            }
            bool tilt = _onDesktop ? state.Secondary2DAxisClick : state.Primary2DAxisClick;
            if (tilt && !_tiltDown && placement.HasHit)
            {
                if (placement.OnWall)
                {
                    caster.PlacementStandsOnWall = !caster.PlacementStandsOnWall;
                }
                else
                {
                    caster.PlacementLeansWithGround = !caster.PlacementLeansWithGround;
                }
                Buzz(0.02f, 0.15f);
            }
            _tiltDown = tilt;

            bool stands = placement.OnWall ? caster.PlacementStandsOnWall : caster.PlacementLeansWithGround;
            BasisPlacementHint.SetTilt(placement.HasHit, stands ? "placement.hint.standUpright" : placement.OnWall ? "placement.hint.baseOnWall" : "placement.hint.matchSurface");
        }

        private static void Place(in BasisPointRaycaster.PlacementResult placement)
        {
            Buzz(0.05f, 0.4f);
            PlacementInput.PlaySoundEffect("press", SMModuleAudio.ActiveMenusVolume);
            TaskCompletionSource<(Vector3, Quaternion, Vector3)> placing = _tcs;
            Vector3 position = placement.Center - placement.Rotation * _localBoundsCenter;
            StopPlacement();
            placing.TrySetResult((position, placement.Rotation, Vector3.one));
        }

        private static void Buzz(float duration, float amplitude)
        {
            if (BasisSettingsDefaults.InteractionHaptics.RawValue)
            {
                PlacementInput.PlayHaptic(duration, amplitude, 0.5f);
            }
        }

        private static void DrawBox(in BasisPointRaycaster.PlacementResult placement)
        {
            if (_box == null)
            {
                _box = CreateOutline("Placement Outline", _hasFront ? 1f : 0f, 0f);
                _arrow = _hasFront ? CreateOutline("Placement Front", 0f, 1f) : null;
            }

            Vector3 size = placement.Extents * 2f;
            Vector3 shown = ClampOutlineScale(size);
            // What had to be made bigger to be seen still rests on the surface.
            Vector3 center = placement.Center;
            if (placement.HasHit)
            {
                center += placement.Normal * PropSpawnPlacement.Reach(placement.Rotation, placement.Normal, (shown - size) * 0.5f);
            }
            _box.transform.SetPositionAndRotation(center, placement.Rotation);
            _box.transform.localScale = shown;

            if (_arrow != null)
            {
                float arrow = Mathf.Clamp(Mathf.Min(shown.x, shown.z) * ArrowShare, SmallestArrow, LargestArrow);
                Vector3 front = new Vector3(0f, shown.y * -0.5f + ArrowThickness, shown.z * 0.5f + arrow * 0.6f);
                _arrow.transform.SetPositionAndRotation(center + placement.Rotation * front, placement.Rotation);
                _arrow.transform.localScale = new Vector3(arrow, ArrowThickness, arrow);
            }
        }

        private static void DrawBeam(in BasisPointRaycaster.PlacementResult placement)
        {
            bool wanted = BasisPlayerInteract.renderInteractLines && (!_onDesktop || (BasisSettingsDefaults.GrabBeamDesktop.RawValue && !BasisPointerVisual.DesktopHidden));
            BasisPlayerInteract interact = BasisPlayerInteract.Instance;
            if (!wanted || interact == null || !BasisLocalCameraDriver.HasInstance || BasisLocalCameraDriver.CameraInstance == null)
            {
                _beam?.Hide();
                return;
            }
            _beam ??= new BasisPointerVisual(false);
            Vector3 end = placement.Point;
            Vector3 origin = BasisPointerVisual.BeamOrigin(PlacementInput.RaycastCoord.position, _onDesktop);
            Color color = BasisRaycastLineCustomization.InteractionLineColor ?? BasisHighlightAccent.Current;
            _beam.DrawLine(interact.PointerAssets, PlacementInput.InteractionLineRenderer, BasisPlayerInteract.RayVisualStart(origin, end), end, BasisLocalCameraDriver.CameraInstance.transform.position, color, color);
        }

        #endregion

        #region SELECTION

        private static BasisRuntimeSpawnRegistry.SpawnInstance selectedInstance;
        public static BasisRuntimeSpawnRegistry.SpawnInstance ActiveInstance { get => selectedInstance; }
        private static GameObject selectedGameObjectRef;
        private static GameObject selectionGameObjectRef;

        /// <summary>
        /// Syncs the selection outline's transform to match the selected object's current world pose and bounds.
        /// </summary>
        private static void SyncOutlineTransform(BasisBundleConnector connector)
        {
            Vector3 worldCenter = selectedGameObjectRef.transform.TransformPoint(connector.Bounds.center);
            selectionGameObjectRef.transform.SetPositionAndRotation(worldCenter, selectedGameObjectRef.transform.rotation);
            selectionGameObjectRef.transform.localScale = ClampOutlineScale(new Vector3(selectedGameObjectRef.transform.localScale.x * connector.Bounds.size.x, selectedGameObjectRef.transform.localScale.y * connector.Bounds.size.y, selectedGameObjectRef.transform.localScale.z * connector.Bounds.size.z));
        }

        public static void SetActiveSelection(BasisRuntimeSpawnRegistry.SpawnInstance spawnInstance)
        {
            if (spawnInstance == null) return;

            if (!BasisRuntimeSpawnRegistry.SpawnedGameobjects.TryGetValue(spawnInstance.LoadedNetID, out GameObject go) || go == null)
            {
                BasisDebug.LogError($"PlacementManager.SetActiveSelection: was unable to find the spawned object instance for spawnInstance.LoadedNetID = {spawnInstance.LoadedNetID} or asset {spawnInstance.Url}");
                return;
            }

            BasisBundleConnector connector = spawnInstance.bundleConnector;
            if (connector == null)
            {
                BasisDebug.LogWarning($"PlacementManager.SetActiveSelection: bundleConnector is null for {spawnInstance.Url}");
                return;
            }

            selectedInstance = spawnInstance;
            selectedGameObjectRef = go;

            // Compute bounds at runtime if the connector still has default (zero-size) bounds
            if (connector.Bounds.size == new BasisBounds().size)
            {
                Bounds unitybounds = CalculateLocalRenderBounds(selectedGameObjectRef);
                connector.Bounds = new BasisBounds(unitybounds.center, unitybounds.size);
            }

            // Create the outline visual if it doesn't exist yet
            if (selectionGameObjectRef == null)
            {
                selectionGameObjectRef = CreateOutline("Selection Outline", 0f, 0f);
                BasisLocalPlayer.AfterSimulateOnLate.AddAction(122, UpdateSelectionOutline);
            }

            SyncOutlineTransform(connector);
        }

        public static void UpdateSelectionOutline()
        {
            if (selectedInstance == null)
                return;

            // selected target was destroyed externally; self-heal so the outline doesn't linger
            if (selectedGameObjectRef == null)
            {
                RemoveActiveSelection();
                return;
            }

            if (selectionGameObjectRef == null) return;

            BasisBundleConnector connector = selectedInstance.bundleConnector;
            if (connector == null) return;

            SyncOutlineTransform(connector);
        }

        public static void RemoveSelectionSpawnInstanceID(BasisRuntimeSpawnRegistry.SpawnInstance spawnInstance)
        {
            if (selectedInstance == null || spawnInstance == null) return;

            if (spawnInstance.LoadedNetID == selectedInstance.LoadedNetID)
            {
                RemoveActiveSelection();
            }
        }

        public static void RemoveActiveSelection()
        {
            try { BasisLocalPlayer.AfterSimulateOnLate.RemoveAction(122, UpdateSelectionOutline); } catch { }

            if (selectionGameObjectRef != null)
            {
                GameObject.Destroy(selectionGameObjectRef);
                selectionGameObjectRef = null;
            }

            selectedInstance = null;
            selectedGameObjectRef = null;
        }

        #endregion

    }
}
