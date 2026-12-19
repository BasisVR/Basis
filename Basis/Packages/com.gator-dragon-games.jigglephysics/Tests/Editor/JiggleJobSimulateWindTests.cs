using NUnit.Framework;
using Unity.Mathematics;

namespace GatorDragonGames.JigglePhysics.Tests {

[TestFixture]
internal unsafe class JiggleJobSimulateWindTests {
    private const float Dt = 0.02f;
    private static readonly float3 Wind = new float3(0f, 0f, 4f);

    private JiggleSimHarness harness;

    [TearDown]
    public void TearDown() {
        harness?.Dispose();
        harness = null;
    }

    private void SetWindScale(float scale) {
        var tree = harness.trees[0];
        tree.windScale = scale;
        harness.trees[0] = tree;
    }

    private JiggleSimHarness BuildChain(JigglePointParameters parameters) {
        var tree = JiggleTestTree.Chain(2, float3.zero, new float3(1f, 0f, 0f), 1f, parameters);
        harness = new JiggleSimHarness(tree, Dt);
        harness.job.windVelocity = Wind;
        harness.job.windGust = 0f;
        return harness;
    }

    private static float ForceStep => math.length(Wind) * Wind.z * JiggleJobSimulate.WindDragPerSpeed * Dt * Dt;

    [Test]
    public void NoWind_LeavesTheChainAtRest() {
        BuildChain(JiggleTestFactory.Params());
        harness.job.windVelocity = float3.zero;

        harness.Step();

        JiggleAssert.AreEqual(new float3(1f, 0f, 0f), harness.Point(2).position, JiggleTestFactory.Tolerance);
    }

    [Test]
    public void Wind_PushesLikeAForceWithoutAirDrag() {
        BuildChain(JiggleTestFactory.Params());

        harness.Step();

        JiggleAssert.AreEqual(new float3(1f, 0f, ForceStep), harness.Point(2).position, JiggleTestFactory.Tolerance);
    }

    [Test]
    public void Wind_AirDragPullsTowardTheMovingAir() {
        BuildChain(JiggleTestFactory.Params(airDrag: 1f));

        harness.Step();

        JiggleAssert.AreEqual(new float3(1f, 0f, ForceStep + Wind.z * Dt), harness.Point(2).position, JiggleTestFactory.Tolerance);
    }

    [Test]
    public void Wind_ZeroTreeScaleStopsIt() {
        BuildChain(JiggleTestFactory.Params(airDrag: 1f));
        SetWindScale(0f);

        harness.Step();

        JiggleAssert.AreEqual(new float3(1f, 0f, 0f), harness.Point(2).position, JiggleTestFactory.Tolerance);
    }

    [Test]
    public void Wind_TreeScaleScalesBothTerms() {
        BuildChain(JiggleTestFactory.Params(airDrag: 1f));
        SetWindScale(0.25f);

        harness.Step();

        JiggleAssert.AreEqual(new float3(1f, 0f, (ForceStep + Wind.z * Dt) * 0.25f), harness.Point(2).position, JiggleTestFactory.Tolerance);
    }
}

}
