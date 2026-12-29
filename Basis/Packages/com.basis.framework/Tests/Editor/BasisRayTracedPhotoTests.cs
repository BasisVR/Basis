using Basis.Scripts.Rendering;
using NUnit.Framework;

namespace Basis.Scripts.Tests
{
    /// <summary>How a photo shares its rays out: no fewer than it always had, inside the limit where that leaves room, and in strips.</summary>
    public class BasisRayTracedPhotoTests
    {
        private static readonly int[][] Sizes = { new[] { 1280, 720 }, new[] { 1920, 1080 }, new[] { 3840, 2160 }, new[] { 7680, 4320 } };

        private static BasisRayTracedPhoto.Request Everything(int size) => new BasisRayTracedPhoto.Request { Width = Sizes[size][0], Height = Sizes[size][1], LightWork = 4, ReflectionWork = 2, OcclusionWork = 1 };

        [Test]
        public void NeverFewerRaysThanFastAndNoLongerThanTheLimitOrFast([Values(0, 1, 2, 3)] int size, [Values(5e3, 1.5e5, 1e6, 4e6, 2e7)] double rate,
            [Values(BasisRayTracedPhotoQuality.Good, BasisRayTracedPhotoQuality.Best)] BasisRayTracedPhotoQuality quality, [Values] bool headset)
        {
            BasisRayTracedPhoto.Request request = Everything(size);
            double budget = BasisRayTracedPhoto.BudgetMs(quality, headset);
            BasisRayTracedPhoto.Plan plan = BasisRayTracedPhoto.Share(request, quality, budget, rate), fast = BasisRayTracedPhoto.Share(request, BasisRayTracedPhotoQuality.Fast, 0.0, rate);

            Assert.That(plan.LightRays, Is.GreaterThanOrEqualTo(8 * plan.LightDivider * plan.LightDivider));
            Assert.That(plan.OcclusionRays, Is.GreaterThanOrEqualTo(6 * plan.OcclusionDivider * plan.OcclusionDivider));
            Assert.That(plan.ReflectionRays, Is.GreaterThanOrEqualTo(1));
            Assert.That(plan.Work / rate, Is.LessThanOrEqualTo(System.Math.Max(budget, 0.0) + fast.Work / rate + 0.01));
            Assert.That(fast.LightRays + fast.ReflectionRays + fast.OcclusionRays, Is.EqualTo(0), "Fast is traced the way a photo always was.");
        }

        [Test]
        public void NoStripIsLongerThanItMay([Values(0, 1, 2, 3)] int size, [Values(1.5e5, 1e6, 4e6)] double rate, [Values] BasisRayTracedPhotoQuality quality)
        {
            BasisRayTracedPhoto.Request request = Everything(size);
            BasisRayTracedPhoto.Plan plan = BasisRayTracedPhoto.Share(request, quality, BasisRayTracedPhoto.BudgetMs(quality, false), rate);
            double limit = BasisRayTracedPhoto.StripMs * rate;
            Assert.That((double)(request.Width / plan.LightDivider) * plan.LightRows * System.Math.Max(8, plan.LightRays) * request.LightWork, Is.LessThanOrEqualTo(limit));
            Assert.That((double)request.Width * plan.ReflectionRows * System.Math.Max(1, plan.ReflectionRays) * request.ReflectionWork, Is.LessThanOrEqualTo(limit));
            Assert.That((double)(request.Width / plan.OcclusionDivider) * plan.OcclusionRows * System.Math.Max(6, plan.OcclusionRays) * request.OcclusionWork, Is.LessThanOrEqualTo(limit));
        }

        [Test]
        public void AFileFromBeforeItIsGood()
        {
            Assert.That(BasisRayTracedPhoto.Sanitize(0), Is.EqualTo(BasisRayTracedPhotoQuality.Good));
            Assert.That(BasisRayTracedPhoto.Sanitize(4), Is.EqualTo(BasisRayTracedPhotoQuality.Good));
            Assert.That(BasisRayTracedPhoto.Sanitize(1), Is.EqualTo(BasisRayTracedPhotoQuality.Fast));
        }
    }
}
