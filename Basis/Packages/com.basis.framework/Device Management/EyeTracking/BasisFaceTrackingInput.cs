using System;
using System.Text.RegularExpressions;
using Basis.BasisUI;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Basis.Scripts.Device_Management.EyeTracking
{
    /// <summary>
    /// Between whatever receives eye and face tracking from other programs, and the settings page: the receiver writes what arrives here,
    /// and listens for a reset. Nothing here depends on how the tracking is received. Main thread only.
    /// </summary>
    [AutoStaticsCleanup]
    public static partial class BasisFaceTrackingInput
    {
        private const int MaxSenders = 8;

        /// <summary>The first <see cref="SenderCount"/> are the programs heard lately.</summary>
        public static BasisFaceTrackingSender[] Senders = MakeSenders();
        public static int SenderCount;

        /// <summary>Above 0 from the first time the program seemed slowed down by Windows, until Basis is closed: its updates per second.</summary>
        public static float ThrottledUpdatesPerSecond;
        /// <summary>With it: how often the data in these updates changed per second. 0 when not known.</summary>
        public static float ThrottledChangesPerSecond;

        /// <summary>Eye tracking (true) or face tracking (false) has to be switched off, until its data is received again.</summary>
        public static event Action<bool> OnReset;

        /// <summary>False while nothing receives eye and face tracking.</summary>
        public static bool CanReset => OnReset != null;

        public static void Reset(bool eyes) => OnReset?.Invoke(eyes);

        /// <summary>
        /// The program has sent too few updates for a while. On Windows 11 and newer, which ignores the timer of programs that are not visible,
        /// the user is told, once.
        /// </summary>
        public static void ReportThrottled(float updatesPerSecond, float changesPerSecond)
        {
            if (ThrottledUpdatesPerSecond > 0f || updatesPerSecond <= 0f || !IsWindows11OrNewer) return;
            ThrottledUpdatesPerSecond = updatesPerSecond;
            ThrottledChangesPerSecond = changesPerSecond;
            BasisFaceTrackingThrottledNotice.Notify();
        }

        private static BasisFaceTrackingSender[] MakeSenders()
        {
            BasisFaceTrackingSender[] senders = new BasisFaceTrackingSender[MaxSenders];
            for (int i = 0; i < senders.Length; i++) senders[i] = new BasisFaceTrackingSender();
            return senders;
        }

        private static int _windows11;

        /// <summary>Windows 11 is build 22000 or newer. Unity gives the build number between brackets.</summary>
        private static bool IsWindows11OrNewer
        {
            get
            {
                if (_windows11 == 0)
                {
                    string os = SystemInfo.operatingSystem ?? string.Empty;
                    bool yes = os.StartsWith("Windows", StringComparison.Ordinal);
                    if (yes)
                    {
                        Match version = Regex.Match(os, @"\((\d+)\.(\d+)\.(\d+)\)");
                        yes = version.Success
                            ? int.Parse(version.Groups[1].Value) > 10 || int.Parse(version.Groups[3].Value) >= 22000
                            : os.StartsWith("Windows 11", StringComparison.Ordinal);
                    }
                    _windows11 = yes ? 1 : -1;
                }
                return _windows11 > 0;
            }
        }
    }
}
