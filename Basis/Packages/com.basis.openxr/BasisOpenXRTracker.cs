using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.TransformBinders.BoneControl;
using UnityEngine;
using UnityEngine.InputSystem;
public class BasisOpenXRTracker : BasisInput
{
    public InputActionProperty Position;
    public InputActionProperty Rotation;
    public InputActionProperty TrackingState;
    [System.NonSerialized]
    public InputDevice InputDevice;

    private InputAction _positionAction;
    private InputAction _rotationAction;
    private InputAction _trackingStateAction;
    private const int TrackingStatePoseMask = 1 | 2;

    public void Initialize(InputDevice device, string usage, string UniqueID, string UnUniqueID, string subSystems)
    {
        InputDevice = device;
        TrackingHardware = BasisTrackingHardware.InsideOut;
        InitializeTracking(UniqueID, UnUniqueID + usage, subSystems, false, BasisBoneTrackedRole.CenterEye);
        var layoutName = device.GetType().Name;
        Position = new InputActionProperty(new InputAction($"Position_{usage}", InputActionType.Value, $"<{layoutName}>{{{usage}}}/devicePosition", expectedControlType: "Vector3"));
        Rotation = new InputActionProperty(new InputAction($"Rotation_{usage}", InputActionType.Value, $"<{layoutName}>{{{usage}}}/deviceRotation", expectedControlType: "Quaternion"));
        TrackingState = new InputActionProperty(new InputAction($"TrackingState_{usage}", InputActionType.Value, $"<{layoutName}>{{{usage}}}/trackingState", expectedControlType: "Integer"));
        Position.action.Enable();
        Rotation.action.Enable();
        TrackingState.action.Enable();

        _positionAction = Position.action;
        _rotationAction = Rotation.action;
        _trackingStateAction = TrackingState.action;
    }
    private void DisableInputActions()
    {
        Position.action?.Disable();
        Rotation.action?.Disable();
        TrackingState.action?.Disable();
    }
    public new void OnDestroy()
    {
        DisableInputActions();
        base.OnDestroy();
    }
    public override void LateDoPollData()
    {
        PollPose();
    }
    public override void RenderPollData()
    {
        PollPose();
        ComputeRaycastDirection(ScaledDeviceCoord.position, ScaledDeviceCoord.rotation, Quaternion.identity);
        UpdateInputEvents();
    }
    private void PollPose()
    {
        // Some tracker layouts expose no trackingState control. In that case require
        // both bound pose controls and validate the values, without inventing state bits.
        PoseLost = InputDevice == null || !InputDevice.added || !InputDevice.enabled
            || _positionAction == null || !_positionAction.enabled || _positionAction.controls.Count == 0
            || _rotationAction == null || !_rotationAction.enabled || _rotationAction.controls.Count == 0;
        if (_positionAction != null)
        {
            Vector3 position = _positionAction.ReadValue<Vector3>();
            PoseLost |= !BasisCalibrationMath.IsUsableTrackerPosition(position);
            ComputeUnscaledDeviceCoord(ref UnscaledDeviceCoord, position);
        }

        if (_rotationAction != null)
        {
            UnscaledDeviceCoord.rotation = _rotationAction.ReadValue<Quaternion>();
        }

        PoseLost |= _trackingStateAction != null && _trackingStateAction.controls.Count > 0
            && (_trackingStateAction.ReadValue<int>() & TrackingStatePoseMask) != TrackingStatePoseMask;

        ConvertToScaledDeviceCoord();
        ControlOnlyAsDevice();
    }
    public override void ShowTrackedVisual()
    {
        if (BasisVisualTracker == null)
        {
            DeviceSupportInformation Match = BasisDeviceManagement.Instance.BasisDeviceNameMatcher.GetAssociatedDeviceMatchableNames(CommonDeviceIdentifier);
            if (Match.CanDisplayPhysicalTracker)
            {
                LoadModelWithKey(Match.DeviceID);
            }
            else
            {
                if (UseFallbackModel())
                {
                    LoadModelWithKey(FallbackDeviceID);
                }
            }
        }
    }
    public override void PlayHaptic(float duration = 0.25F, float amplitude = 0.5F, float frequency = 0.5F)
    {
    }
    public override void PlaySoundEffect(string SoundEffectName, float Volume)
    {
        PlaySoundEffectDefaultImplementation(SoundEffectName, Volume);
    }
}
