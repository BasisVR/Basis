using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.Drivers;
using Basis.Scripts.TransformBinders.BoneControl;
using UnityEngine;

namespace HVR.Freehand.Internal
{
    // The real controller of a hand, from the device that holds the hand's role in Basis' device list, in world space and scaled like the avatar. It does not depend on the avatar or on what
    // moves its hand (an IK override such as Grab IK's). With OpenVR the pose of a controller is where Basis puts the avatar's WRIST (it is 0.1 cm from the tracked wrist), so the tip of
    // the index finger is estimated as a fixed offset from it, in the rotation the hand points with: the device's raycast rotation (RaycastCoord, the rotation the player's pointer uses, which Basis offsets per hand
    // so that it follows the fingers whatever the controller type).
    internal static class FreehandControllerPose
    {
        // From the wrist to the tip of an index finger stretched out on the controller, in the frame of the pointing rotation: metres for an avatar of scale 1 (multiplied by the avatar's
        // scale). A fixed value: no finger is read, neither the controller's nor the avatar's. It was measured once in VR (OpenVR controllers, one avatar) from the avatar's index finger
        // bones; the same value fits both hands (Basis' frames of the two hands give the same coordinates).
        private static Vector3 FingertipOffset = new Vector3(-0.032f, -0.002f, 0.171f);

        // False when no device holds the role (desktop, hand tracking, the tests' fake controllers): the caller falls back to the avatar's hand. position = the controller (the wrist),
        // fingertip = the estimated tip of the index finger for an avatar of scale `scale`.
        internal static bool TryGetFingertip(FreehandControllerHand hand, float scale, out Vector3 position, out Vector3 fingertip)
        {
            position = Vector3.zero;
            fingertip = Vector3.zero;
            if (FreehandControllerInput.Fake != null || FreehandPlayers.Fake != null) return false;
            BasisDeviceManagement management = BasisDeviceManagement.Instance;
            if (management == null) return false;
            BasisBoneTrackedRole role = hand == FreehandControllerHand.Left ? BasisBoneTrackedRole.LeftHand : BasisBoneTrackedRole.RightHand;
            var devices = management.AllInputDevices;
            for (int i = 0, iEnd = devices.Count; i < iEnd; i++)
            {
                BasisInput device = devices[i];
                if (device == null || device.IgnoresPose || !device.TryGetRole(out BasisBoneTrackedRole deviceRole) || deviceRole != role) continue;
                device.GetFinalScaledPose(out Vector3 local, out Quaternion localRotation);   // the player's space, scaled like the avatar, with the device's own offset
                Matrix4x4 playerToWorld = BasisLocalPlayer.localToWorldMatrix;
                position = playerToWorld.MultiplyPoint3x4(local);
                // the direction the hand points: the raycast pose is made from the same device pose every frame, so it is only trusted when it is where the controller is
                Quaternion pointing = device.RaycastCoord.rotation;
                if ((device.RaycastCoord.position - position).sqrMagnitude > 0.05f * 0.05f || (pointing * Vector3.forward).sqrMagnitude < 0.5f) pointing = playerToWorld.rotation * localRotation;
                fingertip = position + pointing * (FingertipOffset * scale);
                return true;
            }
            return false;
        }

        // The tracked wrist of the avatar's hand (what the avatar's hand would do without an override), for comparison in the log.
        private static bool TryGetTrackedWrist(FreehandControllerHand hand, out Vector3 position)
        {
            position = Vector3.zero;
            BasisLocalPlayer player = BasisLocalPlayer.Instance;
            BasisLocalRigDriver rig = player != null ? player.LocalRigDriver : null;
            return rig != null && rig.TryGetTrackedEffector(hand == FreehandControllerHand.Left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand, out position, out _);
        }
    }
}
