using Unity.Scripting.LifecycleManagement;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Common;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.TransformBinders.BoneControl;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using Basis.IK;
using UnityEngine.Jobs;
using UnityEngine.Playables;
using static Basis.Scripts.Avatar.BasisAvatarIKStageCalibration;
using static BasisHeightDriver;
using Basis.Scripts.Debugging;
namespace Basis.Scripts.Drivers
{
    [AutoStaticsCleanup]
    [Serializable]
    public partial class BasisLocalRigDriver
    {
        public static float MinCutoff = 5.5f, Beta = 3.25f, DerivativeCutoff = 3f, SmoothingStrength = 1f;
        const float MinSmoothingStrength = 0.001f;
        [System.NonSerialized] public PlayableGraph PlayableGraph;
        [System.NonSerialized] public readonly BasisPoseSkeleton PoseSkeleton = new BasisPoseSkeleton();
        [System.NonSerialized] public readonly BasisLocomotionPoseSystem LocomotionPose = new BasisLocomotionPoseSystem();
        [System.NonSerialized] public BasisEerieMovement IKJob;
        [System.NonSerialized] public bool IKJobCreated;
        public bool RigLayerActive = true;
        [System.NonSerialized] public bool IKDataReady;
        JobHandle ikSolveHandle;
        bool ikSolveScheduled, ikScatterPending, ikPublishPending;
        public Quaternion LeftHandIKOffset => IKDataReady ? IKJob.offsetRotationLeftHand : Quaternion.identity;
        public Quaternion RightHandIKOffset => IKDataReady ? IKJob.offsetRotationRightHand : Quaternion.identity;
        public Quaternion LeftFootIKOffset => IKDataReady ? IKJob.offsetRotationLeftFoot : Quaternion.identity;
        public Quaternion RightFootIKOffset => IKDataReady ? IKJob.offsetRotationRightFoot : Quaternion.identity;
        private BasisLocalPlayer localPlayer;
        public BasisTransformMapping basisTransformMapping;
        public const int sHips = 0, sHead = 1, sLeftFoot = 2, sRightFoot = 3, sChest = 4, sLeftLowerLeg = 5, sRightLowerLeg = 6, sLeftHand = 7, sRightHand = 8, sLeftLowerArm = 9, sRightLowerArm = 10, sLeftToe = 11, sRightToe = 12, sLeftShoulder = 13, sRightShoulder = 14, SlotCount = 15;
        [NoAutoStaticsCleanup] static readonly string[] SlotNames =
        {
            "Hips", "Head", "LeftFoot", "RightFoot", "Chest", "LeftLowerLeg", "RightLowerLeg", "LeftHand", "RightHand", "LeftLowerArm", "RightLowerArm", "LeftToe", "RightToe", "LeftShoulder", "RightShoulder",
        };
        [System.Diagnostics.Conditional("UNITY_EDITOR")]
        [System.Diagnostics.Conditional("UNITY_INCLUDE_INSTRUMENTATION")]
        private void WatchdogCheckFilterSlots(string stage)
        {
            if (!BasisFiniteWatchdog.Enabled || !posInputs.IsCreated)
            {
                return;
            }
            for (int i = 0; i < SlotCount; i++)
            {
                string slot = i < SlotNames.Length ? SlotNames[i] : i.ToString();
                if (BasisFiniteWatchdog.IsNonFinite((Vector3)posInputs[i]))
                {
                    BasisFiniteWatchdog.ReportValue(stage, $"IK raw position input, slot '{slot}' (bone control OutGoingData, playspace local)", posInputs[i].ToString());
                    return;
                }
                if (BasisFiniteWatchdog.IsNonFinite((Quaternion)rotInputs[i]))
                {
                    BasisFiniteWatchdog.ReportValue(stage, $"IK raw rotation input, slot '{slot}' (bone control OutGoingData, playspace local)", rotInputs[i].ToString());
                    return;
                }
                BasisEuroVec3State posState = euroPosStates[i];
                if (BasisFiniteWatchdog.IsNonFinite((Vector3)posState.hatX) || BasisFiniteWatchdog.IsNonFinite((Vector3)posState.hatDx))
                {
                    BasisFiniteWatchdog.ReportValue(stage, $"IK one-euro POSITION state latched, slot '{slot}' — raw input is finite, so this slot was poisoned on an earlier frame and can never recover", $"hatX={posState.hatX} hatDx={posState.hatDx} mode={posModeNative[i]}");
                    return;
                }
                BasisEuroQuatState rotState = euroRotStates[i];
                if (BasisFiniteWatchdog.IsNonFinite((Quaternion)rotState.prev) || BasisFiniteWatchdog.IsNonFinite((Vector3)rotState.logVecState.hatX) || BasisFiniteWatchdog.IsNonFinite((Vector3)rotState.logVecState.hatDx))
                {
                    BasisFiniteWatchdog.ReportValue(stage, $"IK one-euro ROTATION state latched, slot '{slot}'", $"prev={rotState.prev} hatX={rotState.logVecState.hatX} hatDx={rotState.logVecState.hatDx} mode={rotModeNative[i]}");
                    return;
                }
                if (BasisFiniteWatchdog.IsNonFinite((Vector3)fallbackPosStates[i]))
                {
                    BasisFiniteWatchdog.ReportValue(stage, $"IK fallback position state, slot '{slot}'", fallbackPosStates[i].ToString());
                    return;
                }
                if (BasisFiniteWatchdog.IsNonFinite((Vector3)posOutputs[i]))
                {
                    BasisFiniteWatchdog.ReportValue(stage, $"IK filtered position OUTPUT, slot '{slot}' — input and state are finite, so the filter produced it", $"{posOutputs[i]} mode={posModeNative[i]} tuning={posTuning[i]}");
                    return;
                }
                if (BasisFiniteWatchdog.IsNonFinite((Quaternion)rotOutputs[i]))
                {
                    BasisFiniteWatchdog.ReportValue(stage, $"IK filtered rotation OUTPUT, slot '{slot}'", $"{rotOutputs[i]} mode={rotModeNative[i]} tuning={rotTuning[i]}");
                    return;
                }
            }
        }
        System.IntPtr watchdogStreamPtr;
        string watchdogStreamStage;
        [System.Diagnostics.Conditional("UNITY_EDITOR")]
        [System.Diagnostics.Conditional("UNITY_INCLUDE_INSTRUMENTATION")]
        private unsafe void WatchdogCheckPoseStream(string stage)
        {
            if (!BasisFiniteWatchdog.Enabled || !PoseSkeleton.IsCreated)
            {
                return;
            }
            var stream = PoseSkeleton.Stream;
            Transform[] nodes = PoseSkeleton.Nodes;

            System.IntPtr streamPtr = (System.IntPtr)stream.LocalRotation.GetUnsafeReadOnlyPtr();
            bool bufferReplaced = watchdogStreamPtr != System.IntPtr.Zero && streamPtr != watchdogStreamPtr;
            string previousStage = watchdogStreamStage;
            watchdogStreamPtr = streamPtr;
            watchdogStreamStage = stage;
            System.Text.StringBuilder bad = null;
            int badCount = 0;
            string firstNode = null;
            for (int i = 0; i < stream.Count; i++)
            {
                bool badPosition = BasisFiniteWatchdog.IsNonFinite((Vector3)stream.LocalPosition[i]);
                bool badRotation = BasisFiniteWatchdog.IsNonFinite((Quaternion)stream.LocalRotation[i]);
                if (!badPosition && !badRotation)
                {
                    continue;
                }
                string node = nodes != null && i < nodes.Length && nodes[i] != null ? nodes[i].name : i.ToString();
                badCount++;
                if (bad == null)
                {
                    bad = new System.Text.StringBuilder(512);
                    firstNode = node;
                }

                if (badCount <= 12)
                {
                    bad.Append($"\n    [{i}] '{node}' localPosition={stream.LocalPosition[i]} localRotation={stream.LocalRotation[i]} " + $"translationFree={stream.TranslationFree[i] != 0} bindLength={stream.BindLength[i]} " + $"fitScale={PoseSkeleton.FitScale[i]} writable={System.Array.IndexOf(PoseSkeleton.WriteIndices, i) >= 0}");
                }
            }
            if (bad == null)
            {
                return;
            }
            BasisFiniteWatchdog.ReportValue(stage, $"IK pose stream, first bad node '{firstNode}'", $"{badCount}/{stream.Count} node(s) bad, fitActive={PoseSkeleton.FitActive}, " + $"scatterPending={ikScatterPending}, publishPending={ikPublishPending}, solveScheduled={ikSolveScheduled}" + (bufferReplaced ? $"\n    ** THE STREAM BUFFER WAS REPLACED since '{previousStage}' — the rig was rebuilt mid-frame, so these values are fresh allocation memory, not solve output. **" : $"\n    (same stream buffer as '{previousStage ?? "<first check>"}')") + bad);
        }
        public static bool[] SmoothPos = new bool[SlotCount], SmoothRot = new bool[SlotCount];
        public static bool[] EuroPos = new bool[SlotCount], EuroRot = new bool[SlotCount];
        [Range(0.01f, 60f)] public static float PositionSmoothingHz = 20f;
        [Range(0.01f, 60f)] public static float RotationSmoothingHz = 25f;
        public double timeAccumulator;
        public static Vector3 sPosHips, sPosHead, sPosLeftFoot, sPosRightFoot, sPosChest, sPosLeftLowerLeg;
        public static Vector3 sPosRightLowerLeg, sPosLeftHand, sPosRightHand, sPosLeftLowerArm, sPosRightLowerArm;
        public static Vector3 sPosLeftToe, sPosRightToe;
        public static Quaternion sRotHips, sRotHead, sRotLeftFoot, sRotRightFoot, sRotChest, sRotLeftLowerLeg;
        public static Quaternion sRotRightLowerLeg, sRotLeftHand, sRotRightHand, sRotLeftLowerArm, sRotRightLowerArm;
        public static Quaternion sRotLeftToe, sRotRightToe, sRotLeftShoulder, sRotRightShoulder;
        public static bool hasFallbackState;
        private static float footIKBlendWeightLeft = 0f, footIKBlendWeightRight = 0f;
        private static float footIKBlendWeight = 0f;
        private static float stationaryTimer = 0f;
        private NativeArray<float3> posInputs, posOutputs;
        private NativeArray<quaternion> rotInputs, rotOutputs;
        private NativeArray<byte> posModeNative, rotModeNative;
        private NativeArray<float4> posTuning, rotTuning;
        private NativeArray<float3> fallbackPosStates;
        private NativeArray<quaternion> fallbackRotStates;
        private NativeArray<BasisEuroVec3State> euroPosStates;
        private NativeArray<BasisEuroQuatState> euroRotStates;
        private TransformAccessArray ikPublishTransforms;
        private BasisLocalBoneControl[] ikPublishControls, ikFallbackControls;
        private NativeArray<float3> ikPublishPositions;
        private NativeArray<quaternion> ikPublishRotations;
        public void Initialize(BasisLocalPlayer localPlayer, BasisTransformMapping references)
        {
            this.localPlayer = localPlayer;
            basisTransformMapping = references;
            timeAccumulator = 0f;
        }
        public void BuildBuilder()
        {
            if (localPlayer?.BasisAvatar?.Animator == null || !IKDataReady)
            {
                BasisDebug.LogError("Missing Localplayer || Avatar || Animator || constraint");
                return;
            }
            Animator animator = localPlayer.BasisAvatar.Animator;
            PlayableGraph = animator.playableGraph;
            PlayableGraph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            LocomotionPose.CompleteIfPending();
            CompleteSolveIfPending();

            ikScatterPending = false;
            ikPublishPending = false;
            PoseSkeleton.Build(animator.transform, CollectIKBones(basisTransformMapping));
            PoseSkeleton.SetTranslationFree(basisTransformMapping.Hips);
            BasisEerieMovementSetup.Create(ref IKJob, PoseSkeleton, basisTransformMapping);
            IKJobCreated = true;
            unoverriddenValid = false;
            ResetSmoothingState();
            RefreshBodyFit();
            LocomotionPose.OnRigBuilt();
        }
        public void RefreshBodyFit()
        {
            if (!PoseSkeleton.IsCreated || basisTransformMapping == null)
            {
                return;
            }

            LocomotionPose.CompleteIfPending();
            CompleteSolveIfPending();
            if (!Basis.BasisUI.BasisSettingsDefaults.FBIKBodyFit.RawValue)
            {
                if (PoseSkeleton.FitActive)
                {
                    PoseSkeleton.ResetFit();
                    PoseSkeleton.WriteFittedLocalPositions();
                }
                IKJob.RescaleTposeFit(1f, 1f);
                AppliedBodyFit = BasisBodyFitResult.Identity;
                BasisBodyFitNetworking.UpdateLocalFit(in AppliedBodyFit);
                BasisLocalPlayer.Instance?.BasisLocalFootDriver?.RefreshBodyFitScale();
                RecomputeBindTpose();
                return;
            }
            var measurements = new BasisBodyFitMeasurements
            {
                PlayerEyeHeight = BasisHeightDriver.SizingEyeHeight, PlayerArmSpan = BasisHeightDriver.PlayerArmSpan, AvatarEyeHeight = BasisHeightDriver.AvatarEyeHeight, AvatarArmSpan = BasisHeightDriver.AvatarArmSpan, AvatarShoulderWidth = BasisHeightDriver.AvatarShoulderWidth,

                UniformScale = BasisHeightDriver.AppliedUniformScale,
            };
            BasisBodyFitResult fit = BasisBodyFitCore.Solve( measurements, Basis.BasisUI.BasisSettingsDefaults.FBIKBodyFitMaxDeviation.RawValue);
            BasisBodyFitApply.Apply(PoseSkeleton, basisTransformMapping, fit);
            IKJob.RescaleTposeFit(fit.HasArmFit ? fit.ArmScale : 1f, fit.HasBodyFit ? fit.TorsoScale : 1f);
            AppliedBodyFit = fit;

            BasisBodyFitNetworking.UpdateLocalFit(in fit);

            PoseSkeleton.WriteFittedLocalPositions();
            BasisLocalPlayer.Instance?.BasisLocalFootDriver?.RefreshBodyFitScale();
            RecomputeBindTpose();
            if (fit.HasArmFit)
            {
                BasisDebug.Log($"Body fit: arms scaled {fit.ArmScale:F4}", BasisDebug.LogTag.IK);
            }
            else
            {
                BasisDebug.Log($"Body fit: arms not fitted - {BasisBodyFitCore.Describe(fit.ArmStatus)}", BasisDebug.LogTag.IK);
            }
        }
        public void RecomputeBindTpose()
        {
            BasisLocalPlayer player = BasisLocalPlayer.Instance;
            BasisLocalAvatarDriver avatar = player != null ? player.LocalAvatarDriver : null;
            if (avatar == null || avatar.StoredRolesTransforms == null || player.LocalBoneDriver == null || !PoseSkeleton.IsCreated)
            {
                return;
            }

            Vector3 sole = new Vector3(0f, avatar.TposeSoleOffsetScaled(), 0f);
            foreach (KeyValuePair<BasisBoneTrackedRole, Transform> pair in avatar.StoredRolesTransforms)
            {
                if (pair.Value != null
                    && player.LocalBoneDriver.FindBone(out BasisLocalBoneControl control, pair.Key)
                    && TryGetFittedTposeLocalScaled(pair.Value, out Vector3 position))
                {
                    control.BindTposeScaled = position - sole;
                }
            }
        }
        public static BasisBodyFitResult AppliedBodyFit = BasisBodyFitResult.Identity;
        /// <summary>
        /// Gets a bone's fitted, pose-independent T-pose position in Animator-root coordinates at
        /// the avatar's current rendered scale. This deliberately uses the pose skeleton rest data,
        /// not the live Transform, so tracker calibration is unaffected by the current animation.
        /// </summary>
        public bool TryGetFittedTposeLocalScaled(Transform bone, out Vector3 position)
        {
            position = Vector3.zero;
            Transform animatorRoot = basisTransformMapping != null ? basisTransformMapping.AnimatorRoot : null;
            if (animatorRoot == null
                || !PoseSkeleton.TryGetRestPositionRelativeTo(bone, animatorRoot, out Vector3 restLocal))
            {
                return false;
            }

            // TransformVector includes the current Animator-root and outer-wrapper scale. Removing
            // only the root rotation leaves the same scaled local convention used by TposeLocalScaled
            // and the load-time snapshot, including common 0.01 import scales.
            position = Quaternion.Inverse(animatorRoot.rotation) * animatorRoot.TransformVector(restLocal);
            return float.IsFinite(position.x) && float.IsFinite(position.y) && float.IsFinite(position.z);
        }
        public void SetBodySettings()
        {

            HasRecalibratedRotationOffsets = false;
            Spine();
            BasisLocalBoneControl.HasEvents = true;

            ApplyCalibrationToCurrentAvatar();
            BuildIKPublishArrays();
        }
        public void CleanupBeforeContinue()
        {
            CompleteSolveIfPending();
            BasisLocalPlayer.OnPlayersHeightChangedNextFrame -= OnPlayersHeightChangedNextFrame;
            LocomotionPose.Dispose();
            DisposeFilterArrays();
            DisposeIKPublishArrays();
            if (IKJobCreated)
            {
                IKJob.Destroy();
                IKJob = default;
                IKJobCreated = false;
            }
            unoverriddenValid = false;
            PoseSkeleton.Dispose();
            IKDataReady = false;
        }
        private void EnsureFilterArrays()
        {
            if (posInputs.IsCreated) return;
            posInputs = new NativeArray<float3>(SlotCount, Allocator.Persistent);
            posOutputs = new NativeArray<float3>(SlotCount, Allocator.Persistent);
            rotInputs = new NativeArray<quaternion>(SlotCount, Allocator.Persistent);
            rotOutputs = new NativeArray<quaternion>(SlotCount, Allocator.Persistent);
            posModeNative = new NativeArray<byte>(SlotCount, Allocator.Persistent);
            rotModeNative = new NativeArray<byte>(SlotCount, Allocator.Persistent);
            posTuning = new NativeArray<float4>(SlotCount, Allocator.Persistent);
            rotTuning = new NativeArray<float4>(SlotCount, Allocator.Persistent);
            fallbackPosStates = new NativeArray<float3>(SlotCount, Allocator.Persistent);
            fallbackRotStates = new NativeArray<quaternion>(SlotCount, Allocator.Persistent);
            euroPosStates = new NativeArray<BasisEuroVec3State>(SlotCount, Allocator.Persistent);
            euroRotStates = new NativeArray<BasisEuroQuatState>(SlotCount, Allocator.Persistent);

            for (int i = 0; i < SlotCount; i++)
            {
                rotInputs[i] = quaternion.identity;
                rotOutputs[i] = quaternion.identity;
                fallbackRotStates[i] = quaternion.identity;
            }
        }
        private void DisposeFilterArrays()
        {
            if (posInputs.IsCreated) posInputs.Dispose();
            if (posOutputs.IsCreated) posOutputs.Dispose();
            if (rotInputs.IsCreated) rotInputs.Dispose();
            if (rotOutputs.IsCreated) rotOutputs.Dispose();
            if (posModeNative.IsCreated) posModeNative.Dispose();
            if (rotModeNative.IsCreated) rotModeNative.Dispose();
            if (posTuning.IsCreated) posTuning.Dispose();
            if (rotTuning.IsCreated) rotTuning.Dispose();
            if (fallbackPosStates.IsCreated) fallbackPosStates.Dispose();
            if (fallbackRotStates.IsCreated) fallbackRotStates.Dispose();
            if (euroPosStates.IsCreated) euroPosStates.Dispose();
            if (euroRotStates.IsCreated) euroRotStates.Dispose();
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static byte PickMode(bool smoothEnabled, bool euroEnabled)
        {
            if (!smoothEnabled) return (byte)BasisFilterMode.Passthrough;
            return euroEnabled ? (byte)BasisFilterMode.Euro : (byte)BasisFilterMode.Fallback;
        }
        private static bool SlotTracked(in BasisEerieFrameFacts facts, int slot)
        {
            switch (slot)
            {
                case sHips: return facts.hipsTracked;
                case sHead: return BasisLocalBoneDriver.HeadControl.HasTracked == BasisHasTracked.HasTracker;
                case sLeftFoot: return facts.leftFootTracked;
                case sRightFoot: return facts.rightFootTracked;
                case sChest: return facts.chestTracked;
                case sLeftLowerLeg: return facts.leftKneeTracked;
                case sRightLowerLeg: return facts.rightKneeTracked;
                case sLeftHand: return facts.leftHandWeight > 0f;
                case sRightHand: return facts.rightHandWeight > 0f;
                case sLeftLowerArm: return facts.leftElbowTracked;
                case sRightLowerArm: return facts.rightElbowTracked;
                case sLeftToe: return facts.leftToeTracked;
                case sRightToe: return facts.rightToeTracked;
                case sLeftShoulder: return facts.leftShoulderTracked;
                case sRightShoulder: return facts.rightShoulderTracked;
                default: return false;
            }
        }
        [NoAutoStaticsCleanup] private static readonly float4[] groupPosTuning = new float4[BasisSmoothingProfiles.GroupCount], groupRotTuning = new float4[BasisSmoothingProfiles.GroupCount];
        [NoAutoStaticsCleanup] private static readonly bool[] groupOff = new bool[BasisSmoothingProfiles.GroupCount];
        [NoAutoStaticsCleanup] private static readonly BasisTrackingHardware[] groupHardware = new BasisTrackingHardware[BasisSmoothingProfiles.GroupCount];
        private static void ResolveGroupHardware()
        {
            for (int Index = 0; Index < groupHardware.Length; Index++)
            {
                groupHardware[Index] = BasisTrackingHardware.Unknown;
            }
            BasisDeviceManagement manager = BasisDeviceManagement.Instance;
            if (manager == null)
            {
                return;
            }
            var devices = manager.AllInputDevices;
            for (int Index = 0; Index < devices.Count; Index++)
            {
                BasisInput device = devices[Index];

                if (device == null || device.IsLinked)
                {
                    continue;
                }
                if (!device.TryGetRole(out BasisBoneTrackedRole role) || !BasisSmoothingProfiles.TryGetGroupForRole(role, out int group))
                {
                    continue;
                }
                if ((byte)device.TrackingHardware > (byte)groupHardware[group])
                {
                    groupHardware[group] = device.TrackingHardware;
                }
            }
        }
        private static bool AnyGroupIsAuto(Basis.BasisUI.BasisSettingsDefaults.SmoothingGroupBindings[] groups)
        {
            for (int Index = 0; Index < BasisSmoothingProfiles.GroupCount; Index++)
            {
                if (BasisSmoothingProfiles.IsAuto(groups[Index].Preset.RawValue))
                {
                    return true;
                }
            }
            return false;
        }
        private static void ResolveSmoothingGroups(float deltaTime)
        {
            var groups = Basis.BasisUI.BasisSettingsDefaults.FBIKSmoothingGroups;
            if (AnyGroupIsAuto(groups))
            {
                ResolveGroupHardware();
            }
            for (int Index = 0; Index < BasisSmoothingProfiles.GroupCount; Index++)
            {
                var bindings = groups[Index];
                string preset = bindings.Preset.RawValue;

                if (BasisSmoothingProfiles.IsAuto(preset))
                {
                    preset = BasisSmoothingProfiles.PresetForHardware(groupHardware[Index]);
                }
                groupOff[Index] = BasisSmoothingProfiles.IsOff(preset);
                BasisSmoothingProfile profile;
                float strength;
                if (BasisSmoothingProfiles.IsCustom(preset))
                {
                    profile = new BasisSmoothingProfile( bindings.MinCutoff.RawValue, bindings.Beta.RawValue, DerivativeCutoff, bindings.PositionHz.RawValue, bindings.RotationHz.RawValue);
                    strength = Mathf.Max(0f, bindings.Strength.RawValue);
                }
                else
                {
                    if (!BasisSmoothingProfiles.TryGetPreset(preset, out profile))
                    {
                        profile = new BasisSmoothingProfile(MinCutoff, Beta, DerivativeCutoff, PositionSmoothingHz, RotationSmoothingHz);
                    }
                    strength = Mathf.Max(0f, SmoothingStrength);
                }
                // Strength 0 turns smoothing off for the group; between 0 and 1 the cutoffs rise and it fades toward pass-through.
                if (strength <= MinSmoothingStrength)
                {
                    groupOff[Index] = true;
                    strength = 1f;
                }
                float minCutoff = profile.MinCutoff / strength, dCutoff = profile.DerivativeCutoff / strength;
                groupPosTuning[Index] = new float4(minCutoff, profile.Beta, dCutoff, ExpAlpha(profile.PositionHz / strength, deltaTime));
                groupRotTuning[Index] = new float4(minCutoff, profile.Beta, dCutoff, ExpAlpha(profile.RotationHz / strength, deltaTime));
            }
        }
        public void OnTPose() => OnTPose(BasisLocalAvatarDriver.CurrentlyTposing);
        public void OnTPose(bool currentlyTposing)
        {
            if (currentlyTposing)
            {
                RigLayerActive = false;
                return;
            }
            RigLayerActive = true;
            RestoreAllTrackers();

            var driver = BasisLocalPlayer.Instance?.LocalBoneDriver;
            if (driver?.Controls == null)
            {
                return;
            }
            foreach (var control in driver.Controls)
            {
                control?.OnHasRigChanged?.Invoke(control.HasRigLayer == BasisHasRigLayer.HasRigLayer);
            }
        }
        public void ResetSmoothingState()
        {
            timeAccumulator = 0;
            hasFallbackState = false;

            if (euroPosStates.IsCreated)
            {
                for (int i = 0; i < SlotCount; i++) euroPosStates[i] = default;
            }
            if (euroRotStates.IsCreated)
            {
                for (int i = 0; i < SlotCount; i++) euroRotStates[i] = default;
            }
            if (fallbackRotStates.IsCreated)
            {
                for (int i = 0; i < SlotCount; i++) fallbackRotStates[i] = quaternion.identity;
            }
            if (fallbackPosStates.IsCreated)
            {
                for (int i = 0; i < SlotCount; i++) fallbackPosStates[i] = float3.zero;
            }

            footIKBlendWeightLeft = footIKBlendWeightRight = footIKBlendWeight = 0f;
            stationaryTimer = 0f;
        }
        public static Vector3 ApplyHintBias(BasisBoneTrackedRole hintRole, Vector3 rawPos, Quaternion rawRot)
        {
            if (BasisHintBiasStore.TryGet(hintRole, out var localOffset))
            {
                return rawPos + rawRot * localOffset;
            }
            return rawPos;
        }
        private void PublishIKWorldData(bool posesRead)
        {
            if (!ikPublishTransforms.isCreated || ikPublishTransforms.length != ikPublishControls.Length)
            {
                PublishIKWorldDataMainThread();
                return;
            }
            if (ikPublishControls.Length > 0)
            {
                if (!posesRead)
                {
                    new BasisReadBoneWorldPoseJob
                    {
                        Positions = ikPublishPositions, Rotations = ikPublishRotations,
                    }.RunReadOnly(ikPublishTransforms);
                }
                for (int i = 0; i < ikPublishControls.Length; i++)
                {
                    ikPublishControls[i].SetIKWorldData(ikPublishPositions[i], ikPublishRotations[i]);
                }
            }
            var fallback = ikFallbackControls;
            for (int i = 0; i < fallback.Length; i++)
            {
                var world = fallback[i].OutgoingWorldData;
                fallback[i].SetIKWorldData(world.position, world.rotation);
            }
        }
        private void BuildIKPublishArrays()
        {
            DisposeIKPublishArrays();
            var m = BasisLocalAvatarDriver.Mapping;
            if (m == null) return;
            (BasisLocalBoneControl control, Transform bone, bool has)[] entries =
            {
                (BasisLocalBoneDriver.HeadControl, m.head, m.Hashead), (BasisLocalBoneDriver.NeckControl, m.neck, m.Hasneck), (BasisLocalBoneDriver.ChestControl, m.chest, m.Haschest), (BasisLocalBoneDriver.SpineControl, m.spine, m.Hasspine), (BasisLocalBoneDriver.HipsControl, m.Hips, m.HasHips), (BasisLocalBoneDriver.LeftShoulderControl, m.leftShoulder, m.HasleftShoulder), (BasisLocalBoneDriver.LeftLowerArmControl, m.leftLowerArm, m.HasleftLowerArm), (BasisLocalBoneDriver.LeftHandControl, m.leftHand, m.HasleftHand), (BasisLocalBoneDriver.RightShoulderControl, m.RightShoulder, m.HasRightShoulder), (BasisLocalBoneDriver.RightLowerArmControl, m.RightLowerArm, m.HasRightLowerArm), (BasisLocalBoneDriver.RightHandControl, m.rightHand, m.HasrightHand), (BasisLocalBoneDriver.LeftUpperLegControl, m.LeftUpperLeg, m.HasLeftUpperLeg), (BasisLocalBoneDriver.LeftLowerLegControl, m.LeftLowerLeg, m.HasLeftLowerLeg), (BasisLocalBoneDriver.LeftFootControl, m.leftFoot, m.HasleftFoot), (BasisLocalBoneDriver.LeftToeControl, m.leftToe, m.HasleftToes), (BasisLocalBoneDriver.RightUpperLegControl, m.RightUpperLeg, m.HasRightUpperLeg), (BasisLocalBoneDriver.RightLowerLegControl, m.RightLowerLeg, m.HasRightLowerLeg), (BasisLocalBoneDriver.RightFootControl, m.rightFoot, m.HasrightFoot), (BasisLocalBoneDriver.RightToeControl, m.rightToe, m.HasrightToes), (BasisLocalBoneDriver.EyeControl, null, false), (BasisLocalBoneDriver.MouthControl, null, false),
            };
            var solvedTransforms = new List<Transform>(entries.Length);
            var solvedControls = new List<BasisLocalBoneControl>(entries.Length);
            var fallbackControls = new List<BasisLocalBoneControl>(4);
            foreach (var e in entries)
            {
                if (e.control == null) continue;
                if (e.has && e.bone != null)
                {
                    solvedTransforms.Add(e.bone);
                    solvedControls.Add(e.control);
                }
                else
                {
                    fallbackControls.Add(e.control);
                }
            }
            ikPublishControls = solvedControls.ToArray();
            ikFallbackControls = fallbackControls.ToArray();
            ikPublishTransforms = new TransformAccessArray(solvedTransforms.ToArray());
            ikPublishPositions = new NativeArray<float3>(ikPublishControls.Length, Allocator.Persistent);
            ikPublishRotations = new NativeArray<quaternion>(ikPublishControls.Length, Allocator.Persistent);
        }
        private void DisposeIKPublishArrays()
        {
            if (ikPublishTransforms.isCreated) ikPublishTransforms.Dispose();
            if (ikPublishPositions.IsCreated) ikPublishPositions.Dispose();
            if (ikPublishRotations.IsCreated) ikPublishRotations.Dispose();
            ikPublishControls = null;
            ikFallbackControls = null;
        }
        private static void PublishIKWorldDataMainThread()
        {
            var m = BasisLocalAvatarDriver.Mapping;
            if (m == null) return;
            PublishBoneIK(BasisLocalBoneDriver.HeadControl, m.head, m.Hashead);
            PublishBoneIK(BasisLocalBoneDriver.NeckControl, m.neck, m.Hasneck);
            PublishBoneIK(BasisLocalBoneDriver.ChestControl, m.chest, m.Haschest);
            PublishBoneIK(BasisLocalBoneDriver.SpineControl, m.spine, m.Hasspine);
            PublishBoneIK(BasisLocalBoneDriver.HipsControl, m.Hips, m.HasHips);
            PublishBoneIK(BasisLocalBoneDriver.LeftShoulderControl, m.leftShoulder, m.HasleftShoulder);
            PublishBoneIK(BasisLocalBoneDriver.LeftLowerArmControl, m.leftLowerArm, m.HasleftLowerArm);
            PublishBoneIK(BasisLocalBoneDriver.LeftHandControl, m.leftHand, m.HasleftHand);
            PublishBoneIK(BasisLocalBoneDriver.RightShoulderControl, m.RightShoulder, m.HasRightShoulder);
            PublishBoneIK(BasisLocalBoneDriver.RightLowerArmControl, m.RightLowerArm, m.HasRightLowerArm);
            PublishBoneIK(BasisLocalBoneDriver.RightHandControl, m.rightHand, m.HasrightHand);
            PublishBoneIK(BasisLocalBoneDriver.LeftUpperLegControl, m.LeftUpperLeg, m.HasLeftUpperLeg);
            PublishBoneIK(BasisLocalBoneDriver.LeftLowerLegControl, m.LeftLowerLeg, m.HasLeftLowerLeg);
            PublishBoneIK(BasisLocalBoneDriver.LeftFootControl, m.leftFoot, m.HasleftFoot);
            PublishBoneIK(BasisLocalBoneDriver.LeftToeControl, m.leftToe, m.HasleftToes);
            PublishBoneIK(BasisLocalBoneDriver.RightUpperLegControl, m.RightUpperLeg, m.HasRightUpperLeg);
            PublishBoneIK(BasisLocalBoneDriver.RightLowerLegControl, m.RightLowerLeg, m.HasRightLowerLeg);
            PublishBoneIK(BasisLocalBoneDriver.RightFootControl, m.rightFoot, m.HasrightFoot);
            PublishBoneIK(BasisLocalBoneDriver.RightToeControl, m.rightToe, m.HasrightToes);

            PublishBoneIK(BasisLocalBoneDriver.EyeControl, null, false);
            PublishBoneIK(BasisLocalBoneDriver.MouthControl, null, false);
        }
        private static void PublishBoneIK(BasisLocalBoneControl control, Transform bone, bool has)
        {
            if (control == null) return;
            if (has && bone != null)
            {
                bone.GetPose(out Vector3 position, out Quaternion rotation);
                control.SetIKWorldData(position, rotation);
            }
            else
            {
                var world = control.OutgoingWorldData;
                control.SetIKWorldData(world.position, world.rotation);
            }
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float ExpAlpha(float hz, float dt)
        {
            return 1f - Mathf.Exp(-2f * Mathf.PI * Mathf.Max(0.0001f, hz) * Mathf.Max(0.000001f, dt));
        }
        private void OnPlayersHeightChangedNextFrame(HeightModeChange HeightModeChange)
        {
            ref BasisEerieMovement Data = ref IKJob;
            SetHandCollisionScale(ref Data, BasisHeightDriver.AvatarToDefaultRatioScaledWithAvatarScale);
        }
        public static void SetHandCollisionScale(ref BasisEerieMovement BodyData, float Scale)
        {

            BodyData.handSkin = Basis.BasisUI.BasisSettingsDefaults.FBIKHandSkin.RawValue * Scale;
            BodyData.handRadius = Basis.BasisUI.BasisSettingsDefaults.FBIKHandRadius.RawValue * Scale;
            BodyData.chestRadius = Basis.BasisUI.BasisSettingsDefaults.FBIKChestRadius.RawValue * Scale;
            BodyData.collisionSkin = Basis.BasisUI.BasisSettingsDefaults.FBIKCollisionSkin.RawValue * Scale;
            BasisCalibratedCoords hips = BasisLocalBoneDriver.HipsControl.TposeLocalScaled, spine = BasisLocalBoneDriver.SpineControl.TposeLocalScaled, chest = BasisLocalBoneDriver.ChestControl.TposeLocalScaled, neck = BasisLocalBoneDriver.NeckControl.TposeLocalScaled, head = BasisLocalBoneDriver.HeadControl.TposeLocalScaled;
            float minHeadSpineHeight = 0f;
            minHeadSpineHeight += Vector3.Distance(hips.position, spine.position);
            minHeadSpineHeight += Vector3.Distance(spine.position, chest.position);
            minHeadSpineHeight += Vector3.Distance(chest.position, neck.position);
            minHeadSpineHeight += Vector3.Distance(neck.position, head.position);
            BodyData.minHeadSpineHeight = minHeadSpineHeight * (BodyData.tposeTorsoFitScale > 0f ? BodyData.tposeTorsoFitScale : 1f);

            BodyData.RescaleTposeScalars(BasisEerieMovementSetup.AppliedAvatarScale());
            float chain = BodyData.RalivRestChainLength();
            if (chain > 0f)
            {
                BodyData.minHeadSpineHeight = chain;
            }
        }
        public void Spine()
        {
            if (localPlayer?.BasisAvatar?.Animator == null)
            {
                return;
            }
            if (IKJobCreated)
            {
                IKJob.Destroy();
                IKJobCreated = false;
            }
            unoverriddenValid = false;
            IKJob = default;
            BasisAnimationRiggingHelper.CreateBasisFullBodyRIG(localPlayer, basisTransformMapping, ref IKJob);
            IKDataReady = true;
            BasisLocalPlayer.OnPlayersHeightChangedNextFrame -= OnPlayersHeightChangedNextFrame;
            BasisLocalPlayer.OnPlayersHeightChangedNextFrame += OnPlayersHeightChangedNextFrame;
            OnPlayersHeightChangedNextFrame( HeightModeChange.OnTpose);
            ref BasisEerieMovement data = ref IKJob;
            for (int i = 0; i < BasisEerieMovement.Count; i++)
            {
                int slot = i <= (int)HumanBodyBones.RightToes ? i : (int)HumanBodyBones.UpperChest;
                var bone = (HumanBodyBones)slot;
                var t = ResolveHumanoidBoneTransform(bone);
                if (t == null)
                {
                    continue;
                }
                data.SetWeight(slot, false);
                data.SetOffsetRotation(slot, Quaternion.Inverse(localPlayer.AvatarTransform.rotation) * t.rotation);
                data.SetTargetRotation(slot, t.rotation);
            }
            data.minFactor = 0.95f;
            data.maxFactor = 1.05f;
            ApplyTuningSettings(ref data);
        }
        public static bool HasRecalibratedRotationOffsets;
        public static Quaternion RecalibratedHead, RecalibratedHips, RecalibratedChest, RecalibratedLeftFoot;
        public static Quaternion RecalibratedRightFoot, RecalibratedLeftToe, RecalibratedRightToe;
        public static Quaternion RecalibratedLeftShoulder, RecalibratedRightShoulder;
        private static void ApplyTuningSettings(ref BasisEerieMovement data)
        {
            Vector3 rootUp = BasisLocalPlayer.localToWorldMatrix.MultiplyVector(Vector3.up);
            data.playerUp = rootUp.sqrMagnitude > 1e-8f ? rootUp.normalized : Vector3.up;
            data.moveBodyBackWhenCrouching = Basis.BasisUI.BasisSettingsDefaults.FBIKMoveBodyBackWhenCrouching.RawValue;

            float collisionScale = BasisHeightDriver.AvatarToDefaultRatioScaledWithAvatarScale;

            data.collisionsEnabled = Basis.BasisUI.BasisSettingsDefaults.FBIKCollisionsEnabled.RawValue;
            data.protectElbow = Basis.BasisUI.BasisSettingsDefaults.FBIKProtectElbow.RawValue;

            data.collideTrackedElbow = Basis.BasisUI.BasisSettingsDefaults.FBIKCollideTrackedElbow.RawValue;
            data.elbowHintRotationOnly = Basis.BasisUI.BasisSettingsDefaults.FBIKElbowHintRotationOnly.RawValue;
            data.lockHips = Basis.BasisUI.BasisSettingsDefaults.FBIKLockHips.RawValue;

            data.shoulderSolveEnabled = Basis.BasisUI.BasisSettingsDefaults.FBIKShoulderSolveEnabled.RawValue;

            data.shoulderElevationFactor = Basis.BasisUI.BasisSettingsDefaults.FBIKShoulderElevation.RawValue;
            data.shoulderProtractionFactor = Basis.BasisUI.BasisSettingsDefaults.FBIKShoulderProtraction.RawValue;
            data.shoulderTrackerBlendTime = Basis.BasisUI.BasisSettingsDefaults.FBIKShoulderTrackerBlend.RawValue;
            data.armSwivelSmoothTime = Basis.BasisUI.BasisSettingsDefaults.FBIKArmSwivelSmoothTime.RawValue;
            data.armSwivelMaxRateDeg = Basis.BasisUI.BasisSettingsDefaults.FBIKArmSwivelMaxRate.RawValue;
            data.elbowReachSoftness = Basis.BasisUI.BasisSettingsDefaults.FBIKElbowReachSoftness.RawValue;
            data.kneeReachSoftness = Basis.BasisUI.BasisSettingsDefaults.FBIKKneeReachSoftness.RawValue;

            data.handRadius = Basis.BasisUI.BasisSettingsDefaults.FBIKHandRadius.RawValue * collisionScale;
            data.handSkin = Basis.BasisUI.BasisSettingsDefaults.FBIKHandSkin.RawValue * collisionScale;
            data.chestRadius = Basis.BasisUI.BasisSettingsDefaults.FBIKChestRadius.RawValue * collisionScale;
            data.collisionSkin = Basis.BasisUI.BasisSettingsDefaults.FBIKCollisionSkin.RawValue * collisionScale;
            if (HasRecalibratedRotationOffsets)
            {
                data.offsetRotationHead = RecalibratedHead;
                data.offsetRotationHips = RecalibratedHips;
                data.offsetRotationChest = RecalibratedChest;
                data.offsetRotationLeftFoot = RecalibratedLeftFoot;
                data.offsetRotationRightFoot = RecalibratedRightFoot;
                data.offsetRotationLeftToe = RecalibratedLeftToe;
                data.offsetRotationRightToe = RecalibratedRightToe;
                data.offsetRotationLeftShoulder = RecalibratedLeftShoulder;
                data.offsetRotationRightShoulder = RecalibratedRightShoulder;
            }
        }
        public void DisableAllTrackers() => trackersDisabled = true;
        public bool TryGetLegDiagnostics(int slot, out Basis.IK.BasisLegDiagnostics diagnostics)
        {
            if (IKJobCreated && IKJob.legDiagnostics.IsCreated && (uint)slot < (uint)IKJob.legDiagnostics.Length)
            {
                diagnostics = IKJob.legDiagnostics[slot];
                return true;
            }
            diagnostics = default;
            return false;
        }
        public void RestoreAllTrackers() => trackersDisabled = false;
        public static bool TryFootTargetRotation(Quaternion footRot, Quaternion offset, out Quaternion target)
        {
            target = Quaternion.identity;
            float offSqr = offset.x * offset.x + offset.y * offset.y + offset.z * offset.z + offset.w * offset.w;
            if (!(offSqr > 0.5f)) return false;
            Quaternion result = footRot * Quaternion.Inverse(offset);
            float resSqr = result.x * result.x + result.y * result.y + result.z * result.z + result.w * result.w;
            if (!(resSqr > 0.5f)) return false;
            target = result;
            return true;
        }
        private static bool HasRigLayer(BasisLocalBoneControl control)
        {
            return control.HasRigLayer == BasisHasRigLayer.HasRigLayer;
        }
        private static float RigWeight(BasisLocalBoneControl control)
        {
            if (control.HasRigLayer != BasisHasRigLayer.HasRigLayer) return 0f;
            float w = control.RigLayerWeight;
            return w > 0f ? (w < 1f ? w : 1f) : 0f;
        }
        static List<Transform> CollectIKBones(BasisTransformMapping d) => new List<Transform>
        {
            d.Hips, d.spine, d.chest, d.Upperchest, d.neck, d.head, d.leftShoulder, d.RightShoulder, d.leftUpperArm, d.leftLowerArm, d.leftHand, d.RightUpperArm, d.RightLowerArm, d.rightHand, d.leftUpperArmTwist, d.leftLowerArmTwist, d.RightUpperArmTwist, d.RightLowerArmTwist, d.LeftUpperLeg, d.LeftLowerLeg, d.leftFoot, d.RightUpperLeg, d.RightLowerLeg, d.rightFoot, d.leftToe, d.rightToe,
        };
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void SetOverrideUsage(HumanBodyBones bone, bool enabled)
        {
            ref BasisEerieMovement data = ref IKJob;
            data.SetWeight((int)bone, enabled);
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void SetOverrideData(HumanBodyBones bone, in Vector3 position, in Quaternion rotation)
        {
            ref BasisEerieMovement data = ref IKJob;
            data.SetTargetPosition((int)bone, position);
            data.SetTargetRotation((int)bone, rotation);
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void SetOverrideRotation(HumanBodyBones bone, in Quaternion rotation)
        {
            ref BasisEerieMovement data = ref IKJob;
            data.SetTargetRotation((int)bone, rotation);
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void SetOverrideBlend(HumanBodyBones bone, float blend)
        {
            ref BasisEerieMovement data = ref IKJob;
            data.SetBlend((int)bone, blend);
        }
        public bool TryGetUnoverriddenPose(HumanBodyBones bone, out Vector3 position, out Quaternion rotation)
        {
            int s = BasisEerieMovement.Slot((int)bone);
            if (!unoverriddenValid || s < 0 || s >= BasisEerieMovement.Count || !IKJobCreated || (IKJob.plan.boundSlots & (1u << s)) == 0)
            {
                position = default;
                rotation = Quaternion.identity;
                return false;
            }
            position = unoverriddenPositions[s];
            rotation = s < IKJob.slotOffsets.Length ? unoverriddenRotations[s] * Quaternion.Inverse(IKJob.slotOffsets[s]) : unoverriddenRotations[s];
            return true;
        }
        void CaptureUnoverriddenPose()
        {
            if (!IKJob.unoverriddenPositions.IsCreated || !IKJob.unoverriddenRotations.IsCreated)
            {
                unoverriddenValid = false;
                return;
            }
            IKJob.unoverriddenPositions.CopyTo(unoverriddenPositions);
            IKJob.unoverriddenRotations.CopyTo(unoverriddenRotations);
            unoverriddenValid = true;
        }
        struct EffectorOverride
        {
            public bool on, trackedValid;
            public int anchorSlot;
            public float blend;
            public Vector3 position, trackedPosition;
            public Quaternion rotation, trackedRotation;
        }
        readonly EffectorOverride[] effectors = { Effector(), Effector(), Effector(), Effector() };
        bool anchoredLastSolve;
        static EffectorOverride Effector() => new EffectorOverride { blend = 1f, anchorSlot = -1, rotation = Quaternion.identity, trackedRotation = Quaternion.identity };
        static int EffectorIndex(HumanBodyBones bone)
        {
            switch (bone)
            {
                case HumanBodyBones.LeftHand: return 0;
                case HumanBodyBones.RightHand: return 1;
                case HumanBodyBones.LeftFoot: return 2;
                case HumanBodyBones.RightFoot: return 3;
                default: return -1;
            }
        }
        public static bool IsEffector(HumanBodyBones bone) => EffectorIndex(bone) >= 0;
        public void SetEffectorUsage(HumanBodyBones bone, bool enabled)
        {
            int i = EffectorIndex(bone);
            if (i >= 0) effectors[i].on = enabled;
        }
        public void SetEffectorOverride(HumanBodyBones bone, in Vector3 position, in Quaternion rotation)
        {
            int i = EffectorIndex(bone);
            if (i < 0) return;
            effectors[i].anchorSlot = -1;
            effectors[i].position = position;
            effectors[i].rotation = rotation;
        }
        public static bool CanAnchorEffector(HumanBodyBones bone, HumanBodyBones anchor)
        {
            int i = EffectorIndex(bone), s = BasisEerieMovement.Slot((int)anchor);
            return i >= 0 && s >= 0 && BasisEerieMovement.SlotLimb(s) != i;
        }
        public bool SetEffectorAnchor(HumanBodyBones bone, HumanBodyBones anchor, in Vector3 localPosition, in Quaternion localRotation)
        {
            int s = BasisEerieMovement.Slot((int)anchor);
            if (!CanAnchorEffector(bone, anchor) || (IKJobCreated && (IKJob.plan.boundSlots & (1u << s)) == 0)) return false;
            int i = EffectorIndex(bone);
            effectors[i].anchorSlot = s;
            effectors[i].position = localPosition;
            effectors[i].rotation = localRotation;
            return true;
        }
        public void SetEffectorBlend(HumanBodyBones bone, float blend)
        {
            int i = EffectorIndex(bone);
            if (i >= 0) effectors[i].blend = blend > 0f ? (blend < 1f ? blend : 1f) : 0f;
        }
        public bool TryGetTrackedEffector(HumanBodyBones bone, out Vector3 position, out Quaternion rotation)
        {
            int i = EffectorIndex(bone);
            if (i < 0 || !effectors[i].trackedValid)
            {
                position = default;
                rotation = Quaternion.identity;
                return false;
            }
            position = effectors[i].trackedPosition;
            rotation = effectors[i].trackedRotation;
            return true;
        }
        void ApplyEffectorOverrides()
        {
            ref BasisEerieMovement data = ref IKJob;
            data.unoverriddenLeftArm = data.plan.leftArm;
            data.unoverriddenRightArm = data.plan.rightArm;
            data.unoverriddenLeftLeg = data.plan.leftLeg;
            data.unoverriddenRightLeg = data.plan.rightLeg;
            data.unoverriddenPositionLeftHand = data.targetPositionLeftHand;
            data.unoverriddenPositionRightHand = data.targetPositionRightHand;
            data.unoverriddenPositionLeftLowerLeg = data.targetPositionLeftLowerLeg;
            data.unoverriddenPositionRightLowerLeg = data.targetPositionRightLowerLeg;
            data.unoverriddenRotationLeftHand = data.targetRotationLeftHand;
            data.unoverriddenRotationRightHand = data.targetRotationRightHand;
            data.unoverriddenRotationLeftLowerLeg = data.targetRotationLeftLowerLeg;
            data.unoverriddenRotationRightLowerLeg = data.targetRotationRightLowerLeg;
            int limbs = 0;
            if (ApplyHandEffector(ref effectors[0], ref data.plan.leftArm, ref data.targetPositionLeftHand, ref data.targetRotationLeftHand, data.offsetRotationLeftHand, out data.anchorLeftHand)) limbs |= 1;
            if (ApplyHandEffector(ref effectors[1], ref data.plan.rightArm, ref data.targetPositionRightHand, ref data.targetRotationRightHand, data.offsetRotationRightHand, out data.anchorRightHand)) limbs |= 2;
            if (ApplyFootEffector(ref effectors[2], ref data.plan.leftLeg, ref data.targetPositionLeftLowerLeg, ref data.targetRotationLeftLowerLeg, data.offsetRotationLeftFoot, out data.anchorLeftFoot)) limbs |= 4;
            if (ApplyFootEffector(ref effectors[3], ref data.plan.rightLeg, ref data.targetPositionRightLowerLeg, ref data.targetRotationRightLowerLeg, data.offsetRotationRightFoot, out data.anchorRightFoot)) limbs |= 8;
            data.unoverriddenLimbs = limbs;
            int anchored = 0;
            if (data.anchorLeftHand.anchorSlot >= 0) anchored |= 1;
            if (data.anchorRightHand.anchorSlot >= 0) anchored |= 2;
            if (data.anchorLeftFoot.anchorSlot >= 0) anchored |= 4;
            if (data.anchorRightFoot.anchorSlot >= 0) anchored |= 8;
            data.anchoredLimbs = anchored;
            data.anchorCacheValid = anchoredLastSolve;
            anchoredLastSolve = anchored != 0;
        }
        static bool Anchor(in EffectorOverride e, bool blendPosition, bool blendRotation, out BasisEerieAnchoredEffector anchor)
        {
            anchor = new BasisEerieAnchoredEffector { anchorSlot = e.anchorSlot, localPosition = e.position, localRotation = e.rotation, blend = e.blend, blendPosition = blendPosition, blendRotation = blendRotation };
            return e.anchorSlot >= 0;
        }
        static bool ApplyHandEffector(ref EffectorOverride e, ref BasisEerieArmPlan arm, ref Vector3 targetPosition, ref Quaternion targetRotation, Quaternion offset, out BasisEerieAnchoredEffector anchor)
        {
            anchor = new BasisEerieAnchoredEffector { anchorSlot = -1, localRotation = Quaternion.identity };
            float tracked = arm.solve ? arm.weight : 0f;
            e.trackedValid = tracked > 0f;
            if (e.trackedValid)
            {
                e.trackedPosition = targetPosition;
                e.trackedRotation = targetRotation * offset;
            }
            if (!e.on || !arm.has || !(e.blend > 0f)) return false;
            if (!Anchor(e, tracked > 0f, tracked > 0f, out anchor))
            {
                Quaternion wanted = e.rotation * Quaternion.Inverse(offset);
                targetPosition = tracked > 0f ? Vector3.Lerp(targetPosition, e.position, e.blend) : e.position;
                targetRotation = tracked > 0f ? Quaternion.Slerp(targetRotation, wanted, e.blend) : wanted;
            }
            arm.weight = tracked + (1f - tracked) * e.blend;
            arm.solve = arm.weight > 0f;
            return true;
        }
        static bool ApplyFootEffector(ref EffectorOverride e, ref BasisEerieLegPlan leg, ref Vector3 targetPosition, ref Quaternion targetRotation, Quaternion offset, out BasisEerieAnchoredEffector anchor)
        {
            anchor = new BasisEerieAnchoredEffector { anchorSlot = -1, localRotation = Quaternion.identity };
            float tracked = leg.solve ? leg.weight : 0f;
            e.trackedValid = tracked > 0f;
            if (e.trackedValid)
            {
                e.trackedPosition = targetPosition;
                e.trackedRotation = targetRotation * offset;
            }
            if (!e.on || !leg.has || !(e.blend > 0f)) return false;
            bool blendRotation = tracked > 0f && !leg.preserveTip;
            if (!Anchor(e, tracked > 0f, blendRotation, out anchor))
            {
                Quaternion wanted = e.rotation * Quaternion.Inverse(offset);
                targetPosition = tracked > 0f ? Vector3.Lerp(targetPosition, e.position, e.blend) : e.position;
                targetRotation = blendRotation ? Quaternion.Slerp(targetRotation, wanted, e.blend) : wanted;
            }
            leg.weight = tracked + (1f - tracked) * e.blend;
            leg.solve = leg.weight > 0f;
            leg.preserveTip = false;
            return true;
        }
        readonly Vector3[] unoverriddenPositions = new Vector3[BasisEerieMovement.Count];
        readonly Quaternion[] unoverriddenRotations = new Quaternion[BasisEerieMovement.Count];
        bool unoverriddenValid;
        private Transform ResolveHumanoidBoneTransform(HumanBodyBones bone)
        {

            if (BasisLocalAvatarDriver.Mapping != null && BasisLocalAvatarDriver.Mapping.GetTransform(bone, out Transform refT))
            {
                return refT;
            }

            var animator = localPlayer?.BasisAvatar?.Animator;
            return animator != null ? animator.GetBoneTransform(bone) : null;
        }
        bool frameFootSimScheduled, frameFootReengage, trackersDisabled;
        BasisEerieFrameFacts frameFacts;
        Quaternion frameHipsRotation, frameLeftSimFootRotation, frameRightSimFootRotation, frameLeftElbowToBone, frameRightElbowToBone, frameLeftKneeToBone, frameRightKneeToBone;
        Vector3 framePlayerUpDirection;
        float framePlayerUpScale;
        public void ScheduleLocomotionPose(BasisLocalPlayer player, float deltaTime)
        {
            CompleteSolveIfPending();
            var avatar = player.BasisAvatar;
            Animator animator = avatar != null ? avatar.Animator : null;
            BasisLocoParams frameParams = player.LocalAnimatorDriver.GetLocoParams();
            LocomotionPose.Schedule(this, animator, in frameParams, deltaTime);
        }
        public void SimulateIKDestinations(float deltaTime)
        {
            if (!IKDataReady || !IKJobCreated)
            {
                return;
            }
            if (!PlayableGraph.IsValid())
            {
                return;
            }
            timeAccumulator += Mathf.Max(deltaTime, 1e-6f);
            Step01PrepareFilters(deltaTime);
            Step02FootIK(deltaTime);
            Step03GatherTrackerTargets();
            Step04SmoothTrackerTargets(Mathf.Max(deltaTime, 1e-6f));
            Step05JoinFootSim();
            Step06PushTuning();
            Step07BuildFacts(deltaTime);
            Step08FillTorsoTargets();
            Step09FillFootTargets();
            Step10FillGaitPelvis();
            Step11FillKneeHints();
            Step12FillToeTargets();
            Step13FillKneeBendPreferences();
            Step14FillArmTargets();
            bool basePoseInStream = Step15JoinBasePose();
            ApplyEffectorOverrides();
            Step16ScheduleSolve(deltaTime, basePoseInStream);
            ikPublishPending = true;
        }
        void Step01PrepareFilters(float deltaTime)
        {
            BasisLocalPlayerMarkers.IKDestPrep.Begin();
            EnsureFilterArrays();
            ResolveSmoothingGroups(deltaTime);
            BasisLocalPlayerMarkers.IKDestPrep.End();
        }
        void Step02FootIK(float deltaTime)
        {
            BasisLocalPlayerMarkers.IKDestFootSchedule.Begin();
            BasisLocalFootDriver footDriver = localPlayer.BasisLocalFootDriver;
            ref BasisEerieFrameFacts facts = ref frameFacts;
            facts = default;
            bool fbt = Basis.BasisUI.BasisSettingsDefaults.EnableFBT.RawValue;
            bool leftFoot = fbt && BasisLocalBoneDriver.LeftFootControl.HasTracked == BasisHasTracked.HasTracker, rightFoot = fbt && BasisLocalBoneDriver.RightFootControl.HasTracked == BasisHasTracked.HasTracker;
            facts.deltaTime = deltaTime;
            facts.footSimReady = footDriver.IsInitialized;
            facts.footIKSetting = Basis.BasisUI.BasisSettingsDefaults.FootIKEnabled.RawValue;
            facts.moving = localPlayer.LocalCharacterDriver.IsLocomoting;
            facts.prone = localPlayer.LocalCharacterDriver.IsProne;
            facts.seated = localPlayer.LocalSeatDriver.HipsPinned;
            facts.upright = BasisLocalPlayspaceMover.FlipUpSign > 0f;
            facts.hipsTracked = fbt && BasisLocalBoneDriver.HipsControl.HasTracked == BasisHasTracked.HasTracker;
            facts.chestTracked = fbt && BasisLocalBoneDriver.ChestControl.HasTracked == BasisHasTracked.HasTracker;
            facts.chestFollowsBody = facts.chestTracked && BasisLocalBoneDriver.ChestControl.TrackerFollowsBody;
            facts.leftFootTracked = leftFoot;
            facts.rightFootTracked = rightFoot;
            facts.leftLegTracked = leftFoot || (fbt && BasisLocalBoneDriver.LeftUpperLegControl.HasTracked == BasisHasTracked.HasTracker);
            facts.rightLegTracked = rightFoot || (fbt && BasisLocalBoneDriver.RightUpperLegControl.HasTracked == BasisHasTracked.HasTracker);
            facts.leftKneeTracked = fbt && BasisLocalBoneDriver.LeftLowerLegControl.HasTracked == BasisHasTracked.HasTracker;
            facts.rightKneeTracked = fbt && BasisLocalBoneDriver.RightLowerLegControl.HasTracked == BasisHasTracked.HasTracker;
            facts.leftElbowTracked = HasRigLayer(BasisLocalBoneDriver.LeftLowerArmControl);
            facts.rightElbowTracked = HasRigLayer(BasisLocalBoneDriver.RightLowerArmControl);
            facts.leftShoulderTracked = HasRigLayer(BasisLocalBoneDriver.LeftShoulderControl);
            facts.rightShoulderTracked = HasRigLayer(BasisLocalBoneDriver.RightShoulderControl);
            facts.leftToeTracked = HasRigLayer(BasisLocalBoneDriver.LeftToeControl);
            facts.rightToeTracked = HasRigLayer(BasisLocalBoneDriver.RightToeControl);
            facts.leftHandWeight = RigWeight(BasisLocalBoneDriver.LeftHandControl);
            facts.rightHandWeight = RigWeight(BasisLocalBoneDriver.RightHandControl);
            facts.leftShoulderWeight = RigWeight(BasisLocalBoneDriver.LeftShoulderControl);
            facts.rightShoulderWeight = RigWeight(BasisLocalBoneDriver.RightShoulderControl);
            BasisEeriePlanner.FootIK(ref facts, ref stationaryTimer, ref footIKBlendWeightLeft, ref footIKBlendWeightRight, out frameFootSimScheduled, out frameFootReengage);
            footIKBlendWeight = Mathf.Min(footIKBlendWeightLeft, footIKBlendWeightRight);
            if (frameFootSimScheduled) footDriver.ScheduleSimulate(deltaTime);
            BasisLocalPlayerMarkers.IKDestFootSchedule.End();
        }
        void Step03GatherTrackerTargets()
        {
            BasisLocalPlayerMarkers.IKDestGatherTargets.Begin();
            BasisCalibratedCoords hipsData = BasisLocalBoneDriver.HipsControl.OutGoingData, headData = BasisLocalBoneDriver.HeadControl.OutGoingData, leftFootData = BasisLocalBoneDriver.LeftFootControl.OutGoingData, rightFootData = BasisLocalBoneDriver.RightFootControl.OutGoingData, chestData = BasisLocalBoneDriver.ChestControl.OutGoingData, leftLLData = BasisLocalBoneDriver.LeftLowerLegControl.OutGoingData, rightLLData = BasisLocalBoneDriver.RightLowerLegControl.OutGoingData, leftHandData = BasisLocalBoneDriver.LeftHandControl.OutGoingData, rightHandData = BasisLocalBoneDriver.RightHandControl.OutGoingData, leftLAData = BasisLocalBoneDriver.LeftLowerArmControl.OutGoingData, rightLAData = BasisLocalBoneDriver.RightLowerArmControl.OutGoingData, leftToeData = BasisLocalBoneDriver.LeftToeControl.OutGoingData, rightToeData = BasisLocalBoneDriver.RightToeControl.OutGoingData;
            Quaternion leftShoulderRot = BasisLocalBoneDriver.LeftShoulderControl.OutGoingData.rotation, rightShoulderRot = BasisLocalBoneDriver.RightShoulderControl.OutGoingData.rotation;
            unsafe
            {
                float3* posPtr = (float3*)posInputs.GetUnsafePtr();
                quaternion* rotPtr = (quaternion*)rotInputs.GetUnsafePtr();
                byte* posModePtr = (byte*)posModeNative.GetUnsafePtr();
                byte* rotModePtr = (byte*)rotModeNative.GetUnsafePtr();
                float4* posTunePtr = (float4*)posTuning.GetUnsafePtr();
                float4* rotTunePtr = (float4*)rotTuning.GetUnsafePtr();
                BasisEuroVec3State* euroPosPtr = (BasisEuroVec3State*)euroPosStates.GetUnsafePtr();
                BasisEuroQuatState* euroRotPtr = (BasisEuroQuatState*)euroRotStates.GetUnsafePtr();
                float3* fallbackPosPtr = (float3*)fallbackPosStates.GetUnsafePtr();
                quaternion* fallbackRotPtr = (quaternion*)fallbackRotStates.GetUnsafePtr();
                posPtr[sHips] = hipsData.position;                 rotPtr[sHips] = hipsData.rotation;
                posPtr[sHead] = headData.position;                 rotPtr[sHead] = headData.rotation;
                posPtr[sLeftFoot] = leftFootData.position;         rotPtr[sLeftFoot] = leftFootData.rotation;
                posPtr[sRightFoot] = rightFootData.position;       rotPtr[sRightFoot] = rightFootData.rotation;
                posPtr[sChest] = chestData.position;               rotPtr[sChest] = chestData.rotation;
                posPtr[sLeftLowerLeg] = leftLLData.position;       rotPtr[sLeftLowerLeg] = leftLLData.rotation;
                posPtr[sRightLowerLeg] = rightLLData.position;     rotPtr[sRightLowerLeg] = rightLLData.rotation;
                posPtr[sLeftHand] = leftHandData.position;         rotPtr[sLeftHand] = leftHandData.rotation;
                posPtr[sRightHand] = rightHandData.position;       rotPtr[sRightHand] = rightHandData.rotation;
                posPtr[sLeftLowerArm] = leftLAData.position;       rotPtr[sLeftLowerArm] = leftLAData.rotation;
                posPtr[sRightLowerArm] = rightLAData.position;     rotPtr[sRightLowerArm] = rightLAData.rotation;
                posPtr[sLeftToe] = leftToeData.position;           rotPtr[sLeftToe] = leftToeData.rotation;
                posPtr[sRightToe] = rightToeData.position;         rotPtr[sRightToe] = rightToeData.rotation;
                posPtr[sLeftShoulder] = float3.zero;                rotPtr[sLeftShoulder] = leftShoulderRot;
                posPtr[sRightShoulder] = float3.zero;               rotPtr[sRightShoulder] = rightShoulderRot;
                for (int i = 0; i < SlotCount; i++)
                {
                    byte group = BasisSmoothingProfiles.SlotGroup[i];
                    posTunePtr[i] = groupPosTuning[group];
                    rotTunePtr[i] = groupRotTuning[group];
                    byte newPosMode = (byte)BasisFilterMode.Passthrough;
                    byte newRotMode = (byte)BasisFilterMode.Passthrough;
                    if (!groupOff[group] && SlotTracked(in frameFacts, i))
                    {
                        newPosMode = PickMode(SmoothPos[i], EuroPos[i]);
                        newRotMode = PickMode(SmoothRot[i], EuroRot[i]);
                    }
                    if (newPosMode != posModePtr[i])
                    {
                        euroPosPtr[i] = default;
                        fallbackPosPtr[i] = posPtr[i];
                    }
                    if (newRotMode != rotModePtr[i])
                    {
                        euroRotPtr[i] = default;
                        fallbackRotPtr[i] = rotPtr[i];
                    }
                    posModePtr[i] = newPosMode;
                    rotModePtr[i] = newRotMode;
                }
                posModePtr[sLeftShoulder] = (byte)BasisFilterMode.Passthrough;
                posModePtr[sRightShoulder] = (byte)BasisFilterMode.Passthrough;
            }
            if (!hasFallbackState)
            {
                hasFallbackState = true;
                fallbackPosStates.CopyFrom(posInputs);
                fallbackRotStates.CopyFrom(rotInputs);
            }
            BasisLocalPlayerMarkers.IKDestGatherTargets.End();
        }
        void Step04SmoothTrackerTargets(float safeDt)
        {
            BasisLocalPlayerMarkers.IKDestFilters.Begin();
            Matrix4x4 playspaceMatrix = BasisLocalPlayer.localToWorldMatrix;
            var posJob = new BasisBatchPositionFilterJob
            {
                mode = posModeNative, rawInputs = posInputs, tuning = posTuning, euroStates = euroPosStates, fallbackStates = fallbackPosStates, outputs = posOutputs, dt = safeDt, playspaceToWorld = playspaceMatrix,
            };
            var rotJob = new BasisBatchRotationFilterJob
            {
                mode = rotModeNative, rawInputs = rotInputs, tuning = rotTuning, euroStates = euroRotStates, fallbackStates = fallbackRotStates, outputs = rotOutputs, dt = safeDt, playspaceRotation = playspaceMatrix.rotation,
            };
            posJob.Run(SlotCount);
            rotJob.Run(SlotCount);
            BasisLocalPlayerMarkers.IKDestFilters.End();
            WatchdogCheckFilterSlots("IKDest/PostFilters");
        }
        void Step05JoinFootSim()
        {
            BasisLocalPlayerMarkers.IKDestFootJoin.Begin();
            BasisLocalFootDriver footDriver = localPlayer.BasisLocalFootDriver;
            if (frameFootSimScheduled) footDriver.CompleteSimulate();
            if (frameFootReengage) footDriver.NotifyReEngaging();
            if (frameFootSimScheduled) footDriver.ScheduleSurfaceProbes();
            BasisLocalPlayerMarkers.IKDestFootJoin.End();
        }
        void Step06PushTuning() => ApplyTuningSettings(ref IKJob);
        void Step07BuildFacts(float deltaTime)
        {
            BasisLocalPlayerMarkers.IKDestBuildIKTargets.Begin();
            ref BasisEerieMovement data = ref IKJob;
            ref BasisEerieFrameFacts facts = ref frameFacts;
            BasisLocalFootDriver footDriver = localPlayer.BasisLocalFootDriver;
            Matrix4x4 playspace = BasisLocalPlayer.localToWorldMatrix;
            Vector3 playerUpScaled = playspace.MultiplyVector(Vector3.up);
            framePlayerUpScale = playerUpScaled.magnitude;
            framePlayerUpDirection = framePlayerUpScale > 1e-6f ? playerUpScaled / framePlayerUpScale : Vector3.up;
            if (trackersDisabled)
            {
                facts.hipsTracked = facts.chestTracked = facts.chestFollowsBody = facts.leftLegTracked = facts.rightLegTracked = facts.leftFootTracked = facts.rightFootTracked = facts.leftKneeTracked = facts.rightKneeTracked = false;
                facts.leftElbowTracked = facts.rightElbowTracked = facts.leftShoulderTracked = facts.rightShoulderTracked = facts.leftToeTracked = facts.rightToeTracked = false;
            }
            facts.leftSimFootRotation = BasisEeriePlanner.footRotationFromSim && facts.footSimReady && TryFootTargetRotation(footDriver.LeftFootRotation, data.offsetRotationLeftFoot, out frameLeftSimFootRotation);
            facts.rightSimFootRotation = BasisEeriePlanner.footRotationFromSim && facts.footSimReady && TryFootTargetRotation(footDriver.RightFootRotation, data.offsetRotationRightFoot, out frameRightSimFootRotation);
            facts.leftToeBend = facts.footSimReady && Mathf.Abs(footDriver.LeftToeBendDegrees * footIKBlendWeightLeft) >= 0.01f && footDriver.LeftToeBendAxis.sqrMagnitude >= 1e-6f;
            facts.rightToeBend = facts.footSimReady && Mathf.Abs(footDriver.RightToeBendDegrees * footIKBlendWeightRight) >= 0.01f && footDriver.RightToeBendAxis.sqrMagnitude >= 1e-6f;
            facts.leftElbowRoll = BasisLimbRollStore.TryGet(BasisBoneTrackedRole.LeftLowerArm, out frameLeftElbowToBone);
            facts.rightElbowRoll = BasisLimbRollStore.TryGet(BasisBoneTrackedRole.RightLowerArm, out frameRightElbowToBone);
            facts.leftKneeRoll = BasisLimbRollStore.TryGet(BasisBoneTrackedRole.LeftLowerLeg, out frameLeftKneeToBone);
            facts.rightKneeRoll = BasisLimbRollStore.TryGet(BasisBoneTrackedRole.RightLowerLeg, out frameRightKneeToBone);
            unsafe
            {
                float3* pOut = (float3*)posOutputs.GetUnsafeReadOnlyPtr();
                quaternion* rOut = (quaternion*)rotOutputs.GetUnsafeReadOnlyPtr();
                frameHipsRotation = rOut[sHips];
            }
            BasisEeriePlanner.Frame(ref data, in facts);
            BasisLocalPlayerMarkers.IKDestBuildIKTargets.End();
        }
        void Step08FillTorsoTargets()
        {
            BasisLocalPlayerMarkers.IKDestBuildIKTargets.Begin();
            ref BasisEerieMovement data = ref IKJob;
            unsafe
            {
                float3* pOut = (float3*)posOutputs.GetUnsafeReadOnlyPtr();
                quaternion* rOut = (quaternion*)rotOutputs.GetUnsafeReadOnlyPtr();
                Vector3 hipsPos = pOut[sHips];
                hipsPos -= framePlayerUpDirection * localPlayer.LocalCharacterDriver.landingCrouchEffect;
                ApplyHipsOverrideToTargets(in data, ref hipsPos, ref frameHipsRotation);
                data.targetPositionHips = hipsPos;
                data.targetRotationHips = frameHipsRotation;
                data.targetPositionHead = pOut[sHead];
                data.targetRotationHead = rOut[sHead];
                float restHeadLocalY = BasisLocalBoneDriver.HeadControl.TposeLocalScaled.position.y;
                data.standingHeadHeight = Mathf.Max(0f, restHeadLocalY * framePlayerUpScale);
                if (framePlayerUpScale <= 1e-6f)
                {
                    data.crouchDepth = 0f;
                }
                else
                {
                    Matrix4x4 worldToPlayer = BasisLocalPlayer.localToWorldMatrix.inverse;
                    float headDrop = restHeadLocalY - worldToPlayer.MultiplyPoint3x4((Vector3)pOut[sHead]).y;
                    float eyeDrop = BasisLocalBoneDriver.EyeControl.TposeLocalScaled.position.y - worldToPlayer.MultiplyPoint3x4(BasisLocalBoneDriver.EyeControl.OutgoingWorldData.position).y;
                    data.crouchDepth = Mathf.Max(0f, Mathf.Min(headDrop, eyeDrop) * framePlayerUpScale);
                }
                Vector3 chestPos = pOut[sChest];
                Quaternion chestRot = rOut[sChest];
                data.targetPositionChestRaw = chestPos;
                data.targetPositionChest = chestPos;
                data.targetRotationChest = chestRot;
            }
            BasisLocalPlayerMarkers.IKDestBuildIKTargets.End();
        }
        static void ApplyHipsOverrideToTargets(in BasisEerieMovement data, ref Vector3 position, ref Quaternion rotation)
        {
            int s = BasisEerieMovement.Slot((int)HumanBodyBones.Hips);
            if (s < 0 || s >= data.slotWeights.Length || !data.slotWeights[s] || (data.plan.boundSlots & (1u << s)) == 0 || s >= data.slotPositions.Length || s >= data.slotRotations.Length)
            {
                return;
            }
            float blend = s < data.slotBlends.Length ? data.slotBlends[s] : 1f;
            if (!(blend > 0f))
            {
                return;
            }
            blend = Mathf.Min(blend, 1f);
            Quaternion offset = s < data.slotOffsets.Length ? data.slotOffsets[s] : Quaternion.identity;
            Quaternion overrideRotation = data.slotRotations[s] * offset * Quaternion.Inverse(data.offsetRotationHips);
            position = Vector3.Lerp(position, data.slotPositions[s], blend);
            rotation = Quaternion.Slerp(rotation, overrideRotation, blend);
        }
        void Step09FillFootTargets()
        {
            BasisLocalPlayerMarkers.IKDestBuildIKTargets.Begin();
            ref BasisEerieMovement data = ref IKJob;
            BasisLocalFootDriver footDriver = localPlayer.BasisLocalFootDriver;
            unsafe
            {
                float3* pOut = (float3*)posOutputs.GetUnsafeReadOnlyPtr();
                quaternion* rOut = (quaternion*)rotOutputs.GetUnsafeReadOnlyPtr();
                switch (data.plan.leftLeg.target)
                {
                    case BasisEerieSource.Tracker:
                        data.targetPositionLeftLowerLeg = pOut[sLeftFoot];
                        data.targetRotationLeftLowerLeg = rOut[sLeftFoot];
                        break;
                    case BasisEerieSource.Sim:
                        data.targetPositionLeftLowerLeg = footDriver.LeftFootPosition;
                        if (!data.plan.leftLeg.preserveTip) data.targetRotationLeftLowerLeg = frameLeftSimFootRotation;
                        break;
                }
                switch (data.plan.rightLeg.target)
                {
                    case BasisEerieSource.Tracker:
                        data.targetPositionRightLowerLeg = pOut[sRightFoot];
                        data.targetRotationRightLowerLeg = rOut[sRightFoot];
                        break;
                    case BasisEerieSource.Sim:
                        data.targetPositionRightLowerLeg = footDriver.RightFootPosition;
                        if (!data.plan.rightLeg.preserveTip) data.targetRotationRightLowerLeg = frameRightSimFootRotation;
                        break;
                }
                if (BasisFootRotationDebug.Enabled)
                {
                    if (basisTransformMapping.leftFoot != null) BasisFootRotationDebug.Record("L", Time.time, footIKBlendWeightLeft, data.plan.leftLeg.target == BasisEerieSource.Sim, basisTransformMapping.leftFoot.rotation, data.targetRotationLeftLowerLeg, data.offsetRotationLeftFoot, BasisLocalBoneDriver.LeftFootControl.OutGoingData.rotation, BasisLocalBoneDriver.LeftFootControl.OutgoingWorldData.rotation, (Quaternion)rOut[sLeftFoot], frameFacts.footSimReady ? footDriver.LeftFootRotation : Quaternion.identity);
                    if (basisTransformMapping.rightFoot != null) BasisFootRotationDebug.Record("R", Time.time, footIKBlendWeightRight, data.plan.rightLeg.target == BasisEerieSource.Sim, basisTransformMapping.rightFoot.rotation, data.targetRotationRightLowerLeg, data.offsetRotationRightFoot, BasisLocalBoneDriver.RightFootControl.OutGoingData.rotation, BasisLocalBoneDriver.RightFootControl.OutgoingWorldData.rotation, (Quaternion)rOut[sRightFoot], frameFacts.footSimReady ? footDriver.RightFootRotation : Quaternion.identity);
                }
            }
            BasisLocalPlayerMarkers.IKDestBuildIKTargets.End();
        }
        void Step10FillGaitPelvis()
        {
            if (!IKJob.plan.gaitPelvis)
            {
                return;
            }
            BasisLocalPlayerMarkers.IKDestBuildIKTargets.Begin();
            ref BasisEerieMovement data = ref IKJob;
            BasisLocalFootDriver footDriver = localPlayer.BasisLocalFootDriver;
            data.targetPositionHips += framePlayerUpDirection * (footDriver.ComputeHipBob() * footIKBlendWeight);
            data.targetPositionHips += footDriver.ComputeHipSway() * footIKBlendWeight;
            Quaternion pelvis = Quaternion.Slerp(Quaternion.identity, footDriver.ComputePelvisDelta(), footIKBlendWeight);
            data.targetRotationHips = pelvis * data.targetRotationHips;
            BasisLocalPlayerMarkers.IKDestBuildIKTargets.End();
        }
        void Step11FillKneeHints()
        {
            BasisLocalPlayerMarkers.IKDestBuildIKTargets.Begin();
            ref BasisEerieMovement data = ref IKJob;
            BasisLocalFootDriver footDriver = localPlayer.BasisLocalFootDriver;
            unsafe
            {
                float3* pOut = (float3*)posOutputs.GetUnsafeReadOnlyPtr();
                quaternion* rOut = (quaternion*)rotOutputs.GetUnsafeReadOnlyPtr();
                // Only knee trackers feed a hint. Without one the leg solve builds its own.
                if (data.plan.leftLeg.kneeTracked) data.hintPositionLeftLowerLeg = ApplyHintBias(BasisBoneTrackedRole.LeftLowerLeg, pOut[sLeftLowerLeg], rOut[sLeftLowerLeg]);
                if (data.plan.rightLeg.kneeTracked) data.hintPositionRightLowerLeg = ApplyHintBias(BasisBoneTrackedRole.RightLowerLeg, pOut[sRightLowerLeg], rOut[sRightLowerLeg]);
                if (BasisLegCrouchDebug.Enabled)
                {
                    if (BasisLocalBoneDriver.LeftUpperLegControl.HasIKWorldData && BasisLocalBoneDriver.LeftLowerLegControl.HasIKWorldData && BasisLocalBoneDriver.LeftFootControl.HasIKWorldData)
                    {
                        Vector3 hipL = BasisLocalBoneDriver.LeftUpperLegControl.IKWorldData.position, kneeL = BasisLocalBoneDriver.LeftLowerLegControl.IKWorldData.position;
                        float legLenL = Vector3.Distance(hipL, kneeL) + Vector3.Distance(kneeL, BasisLocalBoneDriver.LeftFootControl.IKWorldData.position);
                        BasisLegCrouchDebug.Record("L", Time.time, data.plan.leftLeg.target == BasisEerieSource.Sim, legLenL, hipL, data.targetPositionLeftLowerLeg, data.hintPositionLeftLowerLeg, kneeL);
                    }
                    if (BasisLocalBoneDriver.RightUpperLegControl.HasIKWorldData && BasisLocalBoneDriver.RightLowerLegControl.HasIKWorldData && BasisLocalBoneDriver.RightFootControl.HasIKWorldData)
                    {
                        Vector3 hipR = BasisLocalBoneDriver.RightUpperLegControl.IKWorldData.position, kneeR = BasisLocalBoneDriver.RightLowerLegControl.IKWorldData.position;
                        float legLenR = Vector3.Distance(hipR, kneeR) + Vector3.Distance(kneeR, BasisLocalBoneDriver.RightFootControl.IKWorldData.position);
                        BasisLegCrouchDebug.Record("R", Time.time, data.plan.rightLeg.target == BasisEerieSource.Sim, legLenR, hipR, data.targetPositionRightLowerLeg, data.hintPositionRightLowerLeg, kneeR);
                    }
                }
            }
            BasisLocalPlayerMarkers.IKDestBuildIKTargets.End();
        }
        void Step12FillToeTargets()
        {
            BasisLocalPlayerMarkers.IKDestBuildIKTargets.Begin();
            ref BasisEerieMovement data = ref IKJob;
            BasisLocalFootDriver footDriver = localPlayer.BasisLocalFootDriver;
            unsafe
            {
                quaternion* rOut = (quaternion*)rotOutputs.GetUnsafeReadOnlyPtr();

                data.leftDrivenTargetRot = rOut[sLeftToe];
                data.rightDrivenTargetRot = rOut[sRightToe];
            }
            if (data.plan.leftLeg.target == BasisEerieSource.Sim)
            {
                data.leftToeBendDeg = footDriver.LeftToeBendDegrees * footIKBlendWeightLeft;
                data.leftToeBendAxis = footDriver.LeftToeBendAxis;
            }
            else
            {
                data.leftToeBendDeg = 0f;
                data.leftToeBendAxis = Vector3.zero;
            }
            if (data.plan.rightLeg.target == BasisEerieSource.Sim)
            {
                data.rightToeBendDeg = footDriver.RightToeBendDegrees * footIKBlendWeightRight;
                data.rightToeBendAxis = footDriver.RightToeBendAxis;
            }
            else
            {
                data.rightToeBendDeg = 0f;
                data.rightToeBendAxis = Vector3.zero;
            }
            BasisLocalPlayerMarkers.IKDestBuildIKTargets.End();
        }
        void Step13FillKneeBendPreferences()
        {
            BasisLocalPlayerMarkers.IKDestBuildIKTargets.Begin();
            ref BasisEerieMovement data = ref IKJob;
            Quaternion leftLowerLeg = BasisLocalBoneDriver.LeftLowerLegControl.OutgoingWorldData.rotation, rightLowerLeg = BasisLocalBoneDriver.RightLowerLegControl.OutgoingWorldData.rotation;
            data.hintRotationLeftLowerLeg = frameFacts.leftKneeRoll ? leftLowerLeg * frameLeftKneeToBone : Quaternion.identity;
            data.hintRotationRightLowerLeg = frameFacts.rightKneeRoll ? rightLowerLeg * frameRightKneeToBone : Quaternion.identity;
            Vector3 hipsRight = frameHipsRotation * Vector3.right;
            data.kneeAnteriorRef = hipsRight;
            data.kneeBendPrefLeft = hipsRight;
            data.kneeBendPrefRight = hipsRight;
            BasisLocalPlayerMarkers.IKDestBuildIKTargets.End();
        }
        void Step14FillArmTargets()
        {
            BasisLocalPlayerMarkers.IKDestBuildIKTargets.Begin();
            ref BasisEerieMovement data = ref IKJob;
            Vector3 llaPos, rlaPos;
            Quaternion llaRot, rlaRot;
            unsafe
            {
                float3* pOut = (float3*)posOutputs.GetUnsafeReadOnlyPtr();
                quaternion* rOut = (quaternion*)rotOutputs.GetUnsafeReadOnlyPtr();

                data.targetPositionLeftHand = pOut[sLeftHand];
                data.targetRotationLeftHand = rOut[sLeftHand];
                data.targetPositionRightHand = pOut[sRightHand];
                data.targetRotationRightHand = rOut[sRightHand];
                llaPos = pOut[sLeftLowerArm];
                llaRot = rOut[sLeftLowerArm];
                data.hintPositionLeftHand = llaPos;
                data.hintRotationLeftHand = frameFacts.leftElbowRoll ? llaRot * frameLeftElbowToBone : Quaternion.identity;
                rlaPos = pOut[sRightLowerArm];
                rlaRot = rOut[sRightLowerArm];
                data.hintPositionRightHand = rlaPos;
                data.hintRotationRightHand = frameFacts.rightElbowRoll ? rlaRot * frameRightElbowToBone : Quaternion.identity;

                data.targetRotationLeftShoulder = rOut[sLeftShoulder];
                data.targetRotationRightShoulder = rOut[sRightShoulder];
            }
            BasisLocalPlayerMarkers.IKDestBuildIKTargets.End();
        }
        bool Step15JoinBasePose()
        {
            BasisLocalPlayerMarkers.IKDestLocoPoseJoin.Begin();
            bool streamPrefilled = LocomotionPose.TryComplete(PoseSkeleton);
            BasisLocalPlayerMarkers.IKDestLocoPoseJoin.End();
            return streamPrefilled;
        }
        void Step16ScheduleSolve(float deltaTime, bool streamPrefilled)
        {
            if (!RigLayerActive || !IKJobCreated || !PoseSkeleton.IsCreated)
            {
                return;
            }
            if (!streamPrefilled)
            {
                BasisLocalPlayerMarkers.IKDestPoseGather.Begin();
                PoseSkeleton.GatherNow();
                BasisLocalPlayerMarkers.IKDestPoseGather.End();
            }
            WatchdogCheckPoseStream(streamPrefilled ? "IKDest/PreFit (stream prefilled by locomotion pose)" : "IKDest/PreFit (stream gathered from bones)");
            BasisLocalPlayerMarkers.IKDestApplyFit.Begin();
            PoseSkeleton.ApplyFit();
            BasisLocalPlayerMarkers.IKDestApplyFit.End();
            WatchdogCheckPoseStream("IKDest/PostApplyFit (body-fit rest positions)");
            BasisLocalPlayerMarkers.IKDestSolve.Begin();
            IKJob.poseStream = PoseSkeleton.Stream;
            IKJob.poseStream.deltaTime = deltaTime;
            BasisIKSolveGizmos.Prepare(ref IKJob);
            ikSolveHandle = IKJob.Schedule();
            ikSolveScheduled = true;
            ikScatterPending = true;
            JobHandle.ScheduleBatchedJobs();
            BasisLocalPlayerMarkers.IKDestSolve.End();
        }
        public void CompleteIKSolve()
        {
            bool solveRan = ikSolveScheduled;
            JobHandle tail = solveRan ? ikSolveHandle : default;
            bool scatterQueued = ikScatterPending && PoseSkeleton.TryScheduleScatter(tail, out tail);
            bool publishQueued = ikPublishPending && CanSchedulePublish();
            if (publishQueued)
            {
                tail = new BasisReadBoneWorldPoseJob { Positions = ikPublishPositions, Rotations = ikPublishRotations }.ScheduleReadOnly(ikPublishTransforms, 32, tail);
            }
            Step17JoinSolve(solveRan || scatterQueued || publishQueued, tail);
            if (solveRan)
            {
                CaptureUnoverriddenPose();
            }
            Step18DrainSolveGizmos(solveRan);
            Step19ScatterPose(scatterQueued);
            if (!ikPublishPending)
            {
                return;
            }
            ikPublishPending = false;
            Step20PublishWorldData(publishQueued);
            Step21SampleRecorders();
        }
        bool CanSchedulePublish() => ikPublishTransforms.isCreated && ikPublishControls.Length > 0 && ikPublishTransforms.length == ikPublishControls.Length;
        void Step17JoinSolve(bool anyQueued, JobHandle tail)
        {
            if (anyQueued)
            {
                BasisLocalPlayerMarkers.IKDestSolveJoin.Begin();
                tail.Complete();
                ikSolveScheduled = false;
                BasisLocalPlayerMarkers.IKDestSolveJoin.End();
            }
        }
        void Step18DrainSolveGizmos(bool solveRan)
        {
            BasisLocalPlayerMarkers.IKDestSolveGizmos.Begin();
            if (solveRan)
            {
                BasisIKSolveGizmos.Drain(ref IKJob, BasisLocalCameraDriver.Position);
            }
            else
            {
                BasisIKSolveGizmos.Hide();
            }
            BasisLocalPlayerMarkers.IKDestSolveGizmos.End();
        }
        void Step19ScatterPose(bool scatterDone)
        {
            if (!ikScatterPending)
            {
                return;
            }
            ikScatterPending = false;

            if (BasisLegSwivelDebug.Enabled)
            {
                if (TryGetLegDiagnostics(0, out Basis.IK.BasisLegDiagnostics dl))
                {
                    BasisLegSwivelDebug.Record("L", Time.time, dl, BendVsAnteriorDeg(IKJob.kneeBendPrefLeft));
                }
                if (TryGetLegDiagnostics(1, out Basis.IK.BasisLegDiagnostics dr))
                {
                    BasisLegSwivelDebug.Record("R", Time.time, dr, BendVsAnteriorDeg(IKJob.kneeBendPrefRight));
                }
            }
            WatchdogCheckPoseStream("IKDest/PostSolve (stream, pre-scatter)");
            if (!scatterDone)
            {
                BasisLocalPlayerMarkers.IKDestPoseScatter.Begin();
                PoseSkeleton.ScatterNow();
                BasisLocalPlayerMarkers.IKDestPoseScatter.End();
            }
            BasisFiniteWatchdog.Checkpoint("IKDest/PostPoseScatter (FBIK solve output)");
        }
        void Step20PublishWorldData(bool posesRead)
        {
            BasisLocalPlayerMarkers.IKDestPublishWorldData.Begin();
            PublishIKWorldData(posesRead);
            BasisLocalPlayerMarkers.IKDestPublishWorldData.End();
        }
        void Step21SampleRecorders()
        {
            ref BasisEerieMovement data = ref IKJob;
            if (BasisCalibrationDebugRecorder.RuntimeActive)
            {
                BasisCalibrationDebugRecorder.RuntimeBone("head", BasisLocalBoneDriver.HeadControl.OutgoingWorldData.rotation, data.offsetRotationHead, BasisLocalAvatarDriver.Mapping.head);
                BasisCalibrationDebugRecorder.RuntimeBone("hips", BasisLocalBoneDriver.HipsControl.OutgoingWorldData.rotation, data.offsetRotationHips, BasisLocalAvatarDriver.Mapping.Hips);
                // What the solver was actually handed (filtered + gait-adjusted), vs the raw control above.
                BasisCalibrationDebugRecorder.RuntimeBone("hipsSolver", data.targetRotationHips, data.offsetRotationHips, BasisLocalAvatarDriver.Mapping.Hips);
                BasisCalibrationDebugRecorder.RuntimeBone("leftFoot", BasisLocalBoneDriver.LeftFootControl.OutgoingWorldData.rotation, data.offsetRotationLeftFoot, BasisLocalAvatarDriver.Mapping.leftFoot);
                BasisCalibrationDebugRecorder.RuntimeBone("rightFoot", BasisLocalBoneDriver.RightFootControl.OutgoingWorldData.rotation, data.offsetRotationRightFoot, BasisLocalAvatarDriver.Mapping.rightFoot);
                Transform animRoot = localPlayer?.BasisAvatar?.Animator != null ? localPlayer.BasisAvatar.Animator.transform : null;
                BasisCalibrationDebugRecorder.RuntimeEndFrame(localPlayer != null ? localPlayer.transform : null, animRoot);
            }
            if (BasisArmIKRuntimeRecorder.Active)
            {
                var armMap = BasisLocalAvatarDriver.Mapping;
                BasisArmIKRuntimeRecorder.Sample( armMap.leftUpperArm, armMap.leftLowerArm, armMap.leftHand, armMap.RightUpperArm, armMap.RightLowerArm, armMap.rightHand, data.targetPositionLeftHand, data.targetPositionRightHand, data.hintPositionLeftHand, data.hintPositionRightHand, data.plan.leftArm.trackerHint, data.plan.rightArm.trackerHint);
            }
        }
        public void CompleteSolveIfPending()
        {
            if (ikSolveScheduled)
            {
                ikSolveHandle.Complete();
                ikSolveScheduled = false;
            }
        }
        float BendVsAnteriorDeg(Vector3 bendNormal)
        {
            Vector3 anterior = IKJob.kneeAnteriorRef;
            if (bendNormal.sqrMagnitude < 1e-8f || anterior.sqrMagnitude < 1e-8f)
            {
                return 0f;
            }
            return Vector3.Angle(bendNormal, anterior);
        }
    }
}
