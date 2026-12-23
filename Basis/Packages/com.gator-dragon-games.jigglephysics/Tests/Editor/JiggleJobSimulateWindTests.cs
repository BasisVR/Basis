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

    private void SetTreeWind(float3 velocity, float gust) {
        var tree = harness.trees[0];
        tree.wind = new float4(velocity, gust);
        tree.hasWind = 1;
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
    public void Wind_CalmTreeWindOverridesGlobal() {
        BuildChain(JiggleTestFactory.Params(airDrag: 1f));
        SetTreeWind(float3.zero, 0f);

        harness.Step();

        JiggleAssert.AreEqual(new float3(1f, 0f, 0f), harness.Point(2).position, JiggleTestFactory.Tolerance);
    }

    [Test]
    public void Wind_TreeWindReplacesGlobal() {
        BuildChain(JiggleTestFactory.Params(airDrag: 1f));
        SetTreeWind(Wind * 0.5f, 0f);

        harness.Step();

        JiggleAssert.AreEqual(new float3(1f, 0f, ForceStep * 0.25f + Wind.z * Dt * 0.5f), harness.Point(2).position, JiggleTestFactory.Tolerance);
    }
}

}
