using Unity.Scripting.LifecycleManagement;
using Basis.IK;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.Drivers;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
[AutoStaticsCleanup]
public static partial class BasisBodyEvidenceSampler
{
    public const int FrameInterval = 5;
    [NoAutoStaticsCleanup] static NativeReference<BasisBodyEvidenceState> sstate;
    static JobHandle handle;
    static bool scheduled;
    static bool allocated;
    static int frameCounter;
    static float secondsSinceLastSample;
    public static bool IsRunning => allocated;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Initialize()
    {
        Shutdown();
        sstate = new NativeReference<BasisBodyEvidenceState>(default, Allocator.Persistent);
        allocated = true;
        frameCounter = 0;
        secondsSinceLastSample = 0f;
        Application.quitting -= Shutdown;
        Application.quitting += Shutdown;
    }
    static void Shutdown()
    {
        if (!allocated)
        {
            return;
        }
        CompleteIfPending();
        if (sstate.IsCreated)
        {
            sstate.Dispose();
        }
        allocated = false;
    }
    public static void ResetEvidence()
    {
        if (!allocated)
        {
            return;
        }
        CompleteIfPending();
        sstate.Value = default;
        frameCounter = 0;
        secondsSinceLastSample = 0f;
        BasisDebug.Log("Body evidence reset; re-observing the player's size.", BasisDebug.LogTag.Avatar);
    }
    static void CompleteIfPending()
    {
        if (scheduled)
        {
            handle.Complete();
            scheduled = false;
        }
    }
    public static void Simulate(float deltaTime)
    {
        if (!allocated)
        {
            return;
        }

        secondsSinceLastSample += deltaTime;

        if (BasisDeviceManagement.IsUserInDesktop())
        {
            return;
        }

        frameCounter++;
        if (frameCounter < FrameInterval)
        {
            return;
        }
        frameCounter = 0;

        CompleteIfPending();

        if (!TryGather(out BasisBodyEvidenceSample sample, out bool hasFloor, out float floorY))
        {
            return;
        }

        secondsSinceLastSample = 0f;

        var job = new BasisBodyEvidenceJob
        {
            State = sstate,
            Sample = sample,
            HasFloor = hasFloor,
            FloorY = floorY,
            MinPlausible = BasisHeightDriver.MinPlausibleBodyMeasure,
            MaxPlausible = BasisHeightDriver.MaxPlausibleBodyMeasure,
        };
        handle = job.Schedule();
        scheduled = true;
        // Self-sufficient kick, same reasoning as BasisAvatarDriver.ScheduleReadBlendShapes and
        // BasisContentSphereBillboardDriver.ScheduleSimulate (project_basis_schedule_kick_audit Round
        // 6): something later in this same frame's LateUpdate always calls
        // JobHandle.ScheduleBatchedJobs() before CompleteIfPending() ever joins this handle, so today
        // this is covered incidentally rather than guaranteed by this function on its own.
        JobHandle.ScheduleBatchedJobs();
    }
    static bool TryGather(out BasisBodyEvidenceSample sample, out bool hasFloor, out float floorY)
    {
        sample = default;
        hasFloor = false;
        floorY = 0f;
        BasisInput head = BasisLocalCameraDriver.Instance?.BasisLockToInput?.BasisInput;
        if (head == null || !head.HasUsableCalibrationPose || SMModuleSitStand.IsSteatedMode || BasisDeviceManagement.Instance == null)
        {
            return false;
        }

        sample.DeltaSeconds = secondsSinceLastSample;
        sample.HeadY = head.UnscaledDeviceCoord.position.y;
        sample.HeadValid = true;
        sample.InjectedVerticalOffset = BasisLocalPlayspaceMover.VerticalOffset + BasisHeightDriver.HeightModeGroundingOffset;
        hasFloor = BasisLocalHeightCalculator.TryGetTrackedFloor(head.UnscaledDeviceCoord.position, out floorY);
        return true;
    }
    public static bool TryGetEyeHeight(out float eyeHeight, out float confidence)
    {
        eyeHeight = 0f;
        confidence = 0f;
        if (!allocated)
        {
            return false;
        }
        CompleteIfPending();
        BasisBodyEvidenceState state = sstate.Value;
        return BasisBodyEvidenceCore.TryGetEstimate(state.Eye, out eyeHeight, out confidence);
    }
    public static bool LooksLikeADifferentPerson()
    {
        if (!allocated)
        {
            return false;
        }
        CompleteIfPending();
        BasisBodyEvidenceState state = sstate.Value;
        return BasisBodyEvidenceCore.LooksLikeADifferentPerson(state.Eye);
    }
    public static void GetSampleCounts(out int eyeSamples)
    {
        eyeSamples = 0;
        if (!allocated)
        {
            return;
        }
        CompleteIfPending();
        BasisBodyEvidenceState state = sstate.Value;
        eyeSamples = state.Eye.SampleCount;
    }
    [BurstCompile]
    struct BasisBodyEvidenceJob : IJob
    {
        public NativeReference<BasisBodyEvidenceState> State;
        public BasisBodyEvidenceSample Sample;
        public bool HasFloor;
        public float FloorY;
        public float MinPlausible, MaxPlausible;
        public void Execute()
        {
            BasisBodyEvidenceState state = State.Value;
            BasisBodyEvidenceCore.Fold(ref state, Sample, HasFloor, FloorY, MinPlausible, MaxPlausible);
            State.Value = state;
        }
    }
}
