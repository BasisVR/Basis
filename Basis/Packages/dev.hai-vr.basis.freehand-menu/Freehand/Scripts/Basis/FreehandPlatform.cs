using Basis.Scripts.Device_Management;
using Basis.Scripts.Drivers;
using UnityEngine;

namespace HVR.Freehand.Internal
{
    // Direct call into Basis (replaces BasisPlatformShim).
    internal static class FreehandPlatform
    {
        // Tests only: forces desktop (true) or VR (false). Null = what Basis detects.
        internal static bool? DesktopOverride;

        internal static bool IsDesktop => DesktopOverride ?? BasisPlatformDetection.IsDesktop;
    }

    // The camera the menu is drawn for and aimed from: the local player's camera from Basis (no Camera.main lookup).
    // Null while Basis has no local camera (e.g. before the player is made); every caller handles that.
    internal static class FreehandCamera
    {
        // Tests only: the camera to use instead of the Basis local camera.
        internal static Camera Override;

        internal static Camera Main => Override != null ? Override : BasisLocalCameraDriver.CameraInstance;
    }
}
