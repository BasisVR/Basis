using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using NUnit.Framework;
using Valve.VR;

public class OpenVRInterfacesTests
{
    private static IEnumerable<TestCaseData> OlderTables()
    {
        yield return new TestCaseData(typeof(IVRSystem), Valve.VR.OpenVR.SystemVersions, "IVRSystem_023",
            new[] { "ComputeDistortionSet", "GetEyeTrackedFoveationCenter", "GetEyeTrackedFoveationCenterForProjection", "SetSDKVersion" });
        yield return new TestCaseData(typeof(IVRInput), Valve.VR.OpenVR.InputVersions, "IVRInput_010",
            new[] { "GetEyeTrackingDataRelativeToNow", "GetEyeTrackingDataForNextFrame" });
        yield return new TestCaseData(typeof(IVRInput), Valve.VR.OpenVR.InputVersions, "IVRInput_011", new string[0]);
        yield return new TestCaseData(typeof(IVROverlay), Valve.VR.OpenVR.OverlayVersions, "IVROverlay_028", new[] { "WaitLatchSync", "GetOverlayLatchedTexture" });
        yield return new TestCaseData(typeof(IVRApplications), Valve.VR.OpenVR.ApplicationsVersions, "IVRApplications_007", new[] { "RegisterSubprocess" });
    }

    [TestCaseSource(nameof(OlderTables))]
    public void OlderTableFillsTheCurrentOne(Type tableType, object versions, string older, string[] missing)
    {
        int count = Marshal.SizeOf(tableType) / IntPtr.Size;
        IntPtr table = Marshal.AllocHGlobal(count * IntPtr.Size);
        try
        {
            for (int i = 0; i < count; i++)
            {
                Marshal.WriteIntPtr(table, i * IntPtr.Size, (IntPtr)(i + 1));
            }
            var asked = new List<string>();
            IntPtr[] entries = Valve.VR.OpenVR.Load(
                name => { asked.Add(name); return name == older ? table : IntPtr.Zero; }, tableType,
                current =>
                {
                    var read = new IntPtr[count];
                    Marshal.Copy(current, read, 0, count);
                    return read;
                },
                out string served, (Valve.VR.OpenVR.InterfaceVersion[])versions);
            Assert.AreEqual(older, served);
            Assert.AreNotEqual(older, asked[0], "the current version comes first");
            var expected = new IntPtr[count];
            var empty = new HashSet<int>();
            foreach (string name in missing)
            {
                empty.Add((int)Marshal.OffsetOf(tableType, name) / IntPtr.Size);
            }
            for (int i = 0, next = 1; i < count; i++)
            {
                expected[i] = empty.Contains(i) ? IntPtr.Zero : (IntPtr)next++;
            }
            CollectionAssert.AreEqual(expected, entries);
        }
        finally
        {
            Marshal.FreeHGlobal(table);
        }
    }

    [Test]
    public void NothingServedGivesNothing()
    {
        Assert.IsNull(Valve.VR.OpenVR.Load(_ => IntPtr.Zero, typeof(IVRSystem), _ => new object(), out string served, Valve.VR.OpenVR.SystemVersions));
        Assert.IsNull(served);
    }

    [TestCase("IVRInput_012", 40u)]
    [TestCase("IVRInput_011", 28u)]
    [TestCase("IVRInput_010", 0u)]
    [TestCase(null, 0u)]
    public void EyeDataSizeFollowsTheVersion(string version, uint size)
    {
        Assert.AreEqual(size, Valve.VR.OpenVR.EyeTrackingDataSizeFor(version));
    }
}
