using Unity.Scripting.LifecycleManagement;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Drivers;
using Basis.Scripts.Networking;
using Basis.Scripts.Networking.Receivers;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
[NoAutoStaticsCleanup]
public class BasisRemoteFaceEyeWriteTests
{
    BasisNetworkReceiver[] savedSnapshot;
    int savedCount;
    uint savedVersion;
    GameObject root;
    Transform left, right;
    BasisNetworkReceiver receiver;
    static ushort nextPlayerId = 20000;
    [SetUp]
    public void SetUp()
    {
        savedSnapshot = BasisNetworkPlayers.ReceiversSnapshot;
        savedCount = BasisNetworkPlayers.ReceiverCount;
        savedVersion = BasisNetworkPlayers.SnapshotVersion;
        BasisRemoteFaceManagement.Dispose();
        BasisRemoteFaceManagement.HasJob = false;
        root = new GameObject("EyeWriteRoot");
        left = new GameObject("LeftEye").transform;
        right = new GameObject("RightEye").transform;
        left.SetParent(root.transform, false);
        right.SetParent(root.transform, false);
        left.localPosition = new Vector3(-0.03f, 0f, 0f);
        right.localPosition = new Vector3(0.03f, 0f, 0f);
        receiver = new BasisNetworkReceiver(++nextPlayerId)
        {
            RemotePlayer = new BasisRemotePlayer
            {
                DisplayName = "EyeWrite",
                UUID = System.Guid.NewGuid().ToString("N"),
            },
        };
        BasisRemoteFaceDriver face = receiver.RemotePlayer.RemoteFaceDriver;
        face.ConfigureEyes(left, right, Vector3.forward, Vector3.up, false, 0f);
        face.FaceGeneration++;
        BasisNetworkPlayers.ReceiversSnapshot = new[] { receiver };
        BasisNetworkPlayers.ReceiverCount = 1;
        BasisNetworkPlayers.SnapshotVersion++;
    }
    [TearDown]
    public void TearDown()
    {
        BasisRemoteFaceManagement.Dispose();
        BasisRemoteFaceManagement.HasJob = false;
        BasisNetworkPlayers.ReceiversSnapshot = savedSnapshot;
        BasisNetworkPlayers.ReceiverCount = savedCount;
        BasisNetworkPlayers.SnapshotVersion = savedVersion;
        Object.DestroyImmediate(root);
    }
    static void Tick(double time)
    {
        BasisRemoteFaceManagement.Simulate(time, 0.016f);
        BasisRemoteFaceManagement.Apply();
    }
    static void Hold(float h, float v)
    {
        BasisRemoteFaceManagement.EyeState eye = BasisRemoteFaceManagement.eyeStates[0];
        eye.isLooking = 0;
        eye.nextLookAroundTime = 1000.0;
        eye.target = new float2(h, v);
        BasisRemoteFaceManagement.eyeStates[0] = eye;
        BasisRemoteFaceManagement.eyeOut[0] = new BasisRemoteFaceManagement.EyeOutput { vL = v, hL = h, vR = v, hR = h };
    }
    static void AssertRotation(Quaternion expected, Transform eye, string why)
    {
        Assert.That(Quaternion.Angle(expected, eye.localRotation), Is.LessThan(0.01f), why);
    }
    Quaternion HeldPose(out Quaternion rightPose)
    {
        Tick(0.0);
        Hold(0.3f, 0.1f);
        Tick(0.02);
        Quaternion leftPose = left.localRotation;
        rightPose = right.localRotation;
        Assert.That(Quaternion.Angle(Quaternion.identity, leftPose), Is.GreaterThan(5f), "the held look turns the eye");
        Assert.AreEqual(2, BasisRemoteFaceManagement.eyeWrite[0], "a changed look is written");
        Tick(0.04);
        Assert.AreEqual(1, BasisRemoteFaceManagement.eyeWrite[0], "an unchanged look is not written again");
        return leftPose;
    }
    [Test]
    public void HeldLook_IsWrittenOnceAndMatchesTheMainThreadPath()
    {
        Quaternion leftPose = HeldPose(out Quaternion rightPose);
        BasisRemoteFaceDriver reference = new BasisRemoteFaceDriver();
        Transform refLeft = new GameObject("RefLeft").transform, refRight = new GameObject("RefRight").transform;
        refLeft.SetParent(root.transform, false);
        refRight.SetParent(root.transform, false);
        refLeft.localPosition = left.localPosition;
        refRight.localPosition = right.localPosition;
        reference.ConfigureEyes(refLeft, refRight, Vector3.forward, Vector3.up, false, 0f);
        reference.ApplyEyeRotations(0.1f, 0.3f, 0.1f, 0.3f);
        AssertRotation(refLeft.localRotation, left, "left eye matches ApplyEyeRotations");
        AssertRotation(refRight.localRotation, right, "right eye matches ApplyEyeRotations");
        left.localRotation = Quaternion.identity;
        Tick(0.06);
        AssertRotation(Quaternion.identity, left, "a held look leaves the transform alone");
        BasisRemoteFaceManagement.EyeState eye = BasisRemoteFaceManagement.eyeStates[0];
        eye.target = new float2(-0.3f, 0f);
        eye.isLooking = 1;
        BasisRemoteFaceManagement.eyeStates[0] = eye;
        Tick(0.08);
        Assert.AreEqual(2, BasisRemoteFaceManagement.eyeWrite[0]);
        Assert.That(Quaternion.Angle(Quaternion.identity, left.localRotation), Is.GreaterThan(1f), "a new look writes again");
        Assert.That(Quaternion.Angle(leftPose, left.localRotation), Is.GreaterThan(1f));
        Assert.That(Quaternion.Angle(rightPose, right.localRotation), Is.GreaterThan(1f));
    }
    [Test]
    public void OverrideCleared_RewritesTheHeldLook()
    {
        Quaternion leftPose = HeldPose(out Quaternion rightPose);
        receiver.RemotePlayer.RemoteFaceDriver.OverrideEye = true;
        Tick(0.06);
        left.localRotation = Quaternion.identity;
        right.localRotation = Quaternion.identity;
        receiver.RemotePlayer.RemoteFaceDriver.OverrideEye = false;
        Hold(0.3f, 0.1f);
        Tick(0.08);
        AssertRotation(leftPose, left, "the job writes again once face tracking lets go");
        AssertRotation(rightPose, right, "the job writes again once face tracking lets go");
    }
    [Test]
    public void FaceGenerationBump_RewritesTheHeldLook()
    {
        Quaternion leftPose = HeldPose(out Quaternion rightPose);
        left.localRotation = Quaternion.identity;
        right.localRotation = Quaternion.identity;
        receiver.RemotePlayer.RemoteFaceDriver.FaceGeneration++;
        Tick(0.06);
        AssertRotation(leftPose, left, "a recalibrated face is written");
        AssertRotation(rightPose, right, "a recalibrated face is written");
    }
    [Test]
    public void SnapshotChange_RewritesTheHeldLook()
    {
        Quaternion leftPose = HeldPose(out Quaternion rightPose);
        left.localRotation = Quaternion.identity;
        BasisNetworkPlayers.SnapshotVersion++;
        Tick(0.06);
        AssertRotation(leftPose, left, "a membership change rewrites every eye");
    }
}
