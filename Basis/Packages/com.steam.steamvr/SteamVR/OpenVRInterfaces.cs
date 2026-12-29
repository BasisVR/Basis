#if !OPENVR_XR_API

using System;
using System.Runtime.InteropServices;

namespace Valve.VR
{
    /// <summary>
    /// Loads an interface in the newest version the runtime serves. Newer versions insert functions in the middle of a table, so the
    /// entries of an older table are moved to their place in the current one and the functions it lacks stay empty: calling one throws.
    /// </summary>
    public partial class OpenVR
    {
        private static string servedSystemVersion;
        private static string servedInputVersion;

        /// <summary>The size to pass with <see cref="VREyeTrackingData_t"/>, without the openness fields before IVRInput_012, or 0 where eye tracking data is not served.</summary>
        public static uint EyeTrackingDataSize
        {
            get
            {
                if (Input == null)
                {
                    return 0;
                }
                return EyeTrackingDataSizeFor(servedInputVersion);
            }
        }

        internal static uint EyeTrackingDataSizeFor(string inputVersion)
        {
            switch (inputVersion)
            {
                case IVRInput_Version: return (uint)Marshal.SizeOf(typeof(VREyeTrackingData_t));
                case "IVRInput_011": return (uint)Marshal.OffsetOf(typeof(VREyeTrackingData_t), nameof(VREyeTrackingData_t.flEyeOpenness0));
                default: return 0;
            }
        }

        internal static InterfaceVersion[] SystemVersions => new[] { new InterfaceVersion(IVRSystem_Version), new InterfaceVersion("IVRSystem_023", 4, 35, 36, 50) };
        internal static InterfaceVersion[] InputVersions => new[] { new InterfaceVersion(IVRInput_Version), new InterfaceVersion("IVRInput_011"), new InterfaceVersion("IVRInput_010", 12, 13) };
        internal static InterfaceVersion[] OverlayVersions => new[] { new InterfaceVersion(IVROverlay_Version), new InterfaceVersion("IVROverlay_028", 48, 68) };
        internal static InterfaceVersion[] ApplicationsVersions => new[] { new InterfaceVersion(IVRApplications_Version), new InterfaceVersion("IVRApplications_007", 29) };

        private static CVRSystem LoadSystem()
        {
            return Load(ServedTable, typeof(IVRSystem), table => new CVRSystem(table), out servedSystemVersion, SystemVersions);
        }

        private static CVRInput LoadInput()
        {
            return Load(ServedTable, typeof(IVRInput), table => new CVRInput(table), out servedInputVersion, InputVersions);
        }

        private static CVROverlay LoadOverlay()
        {
            return Load(ServedTable, typeof(IVROverlay), table => new CVROverlay(table), out _, OverlayVersions);
        }

        private static CVRApplications LoadApplications()
        {
            return Load(ServedTable, typeof(IVRApplications), table => new CVRApplications(table), out _, ApplicationsVersions);
        }

        /// <summary>One version of an interface and the entries of the current table it lacks, by index and ascending.</summary>
        internal readonly struct InterfaceVersion
        {
            public readonly string Name;
            public readonly int[] Missing;

            public InterfaceVersion(string name, params int[] missing)
            {
                Name = name;
                Missing = missing;
            }
        }

        internal static T Load<T>(Func<string, IntPtr> source, Type tableType, Func<IntPtr, T> create, out string served, InterfaceVersion[] versions) where T : class
        {
            foreach (InterfaceVersion version in versions)
            {
                IntPtr table = source(version.Name);
                if (table == IntPtr.Zero)
                {
                    continue;
                }
                served = version.Name;
                if (version.Missing.Length == 0)
                {
                    return create(table);
                }
                IntPtr current = Marshal.AllocHGlobal(Marshal.SizeOf(tableType));
                try
                {
                    int count = Marshal.SizeOf(tableType) / IntPtr.Size;
                    int skipped = 0;
                    for (int i = 0; i < count; i++)
                    {
                        bool missing = skipped < version.Missing.Length && version.Missing[skipped] == i;
                        IntPtr entry = missing ? IntPtr.Zero : Marshal.ReadIntPtr(table, (i - skipped) * IntPtr.Size);
                        Marshal.WriteIntPtr(current, i * IntPtr.Size, entry);
                        if (missing)
                        {
                            skipped++;
                        }
                    }
                    return create(current);
                }
                finally
                {
                    Marshal.FreeHGlobal(current);
                }
            }
            served = null;
            return null;
        }

        private static IntPtr ServedTable(string version)
        {
            EVRInitError error = EVRInitError.None;
            IntPtr table = GetGenericInterface(FnTable_Prefix + version, ref error);
            // A compatibility layer may return no table for a version it lacks and report no error.
            return error == EVRInitError.None ? table : IntPtr.Zero;
        }
    }
}
#endif
