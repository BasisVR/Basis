using System;
using Basis.Scripts.Device_Management;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
#if BASIS_HAS_RTAO && !UNITY_ANDROID && !UNITY_WEBGL
using Basis.Rendering.RTAO;
#endif

namespace Basis.Scripts.Rendering
{
    /// <summary>How long a photo may trace its light for. Numbered as saved; zero, as in files from before it, is Good.</summary>
    public enum BasisRayTracedPhotoQuality
    {
        /// <summary>No longer than a photo always took.</summary>
        Fast = 1,
        Good = 2,
        Best = 3
    }

    /// <summary>
    /// Works out how many rays a photo casts for every pixel. A photo is one moment, so they are all cast in its own
    /// render: the picture stands still for as long as that takes, and what a second of this device's rays comes to
    /// decides how many fit. The first photo in a world goes by the live view, the ones after it by the last photo.
    /// </summary>
    [AutoStaticsCleanup]
    public static partial class BasisRayTracedPhoto
    {
        /// <summary>
        /// What one submission may take by the estimate. The driver gives up at two seconds, so an estimate five times
        /// too low still leaves it far from that.
        /// </summary>
        public const double StripMs = 20.0;

        /// <summary>With fewer rays than these per pixel the grain shows, and four times as many at half the size look better.</summary>
        public const int LightRaysAtFullSize = 16, OcclusionRaysAtFullSize = 8;

        // Never fewer over the picture than a photo has always had, whatever the limit says.
        private const int LeastLightRays = 8, LeastOcclusionRays = 6;
        private const double UnknownRate = 1.5e5, UnknownComputeRate = 1e4, SlowestRate = 5e3, FastestRate = 2e7;

        /// <summary>What there is to trace, in rays of any kind.</summary>
        public struct Request
        {
            public int Width, Height;
            /// <summary>What one ray per pixel turns into, zero where that part is not traced.</summary>
            public int LightWork, ReflectionWork, OcclusionWork;
        }

        public struct Plan
        {
            public int LightRays, LightDivider, LightRows;
            public int ReflectionRays, ReflectionRows;
            public int OcclusionRays, OcclusionDivider, OcclusionRows;
            public double Work;
        }

        private static double rate, plannedMs, startedAt;
        private static string rateWorld;
        private static bool rateFromPhoto, open;
        private static BasisRayTracedPhotoQuality quality;
        private static Request request;
        private static Plan plan;
        private static int pathRays;
        private static readonly FrameTiming[] timings = new FrameTiming[4];

        public static BasisRayTracedPhotoQuality Sanitize(int value) => value >= (int)BasisRayTracedPhotoQuality.Fast && value <= (int)BasisRayTracedPhotoQuality.Best ? (BasisRayTracedPhotoQuality)value : BasisRayTracedPhotoQuality.Good;

        public static double BudgetMs(BasisRayTracedPhotoQuality quality, bool headset)
        {
            switch (quality)
            {
                case BasisRayTracedPhotoQuality.Best: return headset ? 250.0 : 800.0;
                case BasisRayTracedPhotoQuality.Good: return headset ? 100.0 : 250.0;
                default: return 0.0;
            }
        }

        /// <summary>Shares the rays out. Zero for a part means it is traced the way a photo always was.</summary>
        public static Plan Share(in Request request, BasisRayTracedPhotoQuality quality, double budgetMs, double raysPerMs)
        {
            Plan plan = new Plan { LightDivider = 1, OcclusionDivider = 1 };
            double pixels = (double)request.Width * request.Height, strip = StripMs * raysPerMs;
            if (quality == BasisRayTracedPhotoQuality.Fast)
            {
                plan.LightRows = Rows(strip, request, 1, LeastLightRays, request.LightWork);
                plan.ReflectionRows = Rows(strip, request, 1, 1, request.ReflectionWork);
                plan.OcclusionRows = Rows(strip, request, 1, LeastOcclusionRays, request.OcclusionWork);
                plan.Work = pixels * ((double)LeastLightRays * request.LightWork + request.ReflectionWork + (double)LeastOcclusionRays * request.OcclusionWork);
                return plan;
            }

            bool best = quality == BasisRayTracedPhotoQuality.Best;
            double left = budgetMs * raysPerMs;
            double shares = (request.LightWork > 0 ? 2.0 : 0.0) + (request.ReflectionWork > 0 ? 1.0 : 0.0) + (request.OcclusionWork > 0 ? 1.0 : 0.0);

            if (request.OcclusionWork > 0)
            {
                double perRay = pixels * request.OcclusionWork;
                int rays = Fit(left / shares, perRay);
                if (rays < OcclusionRaysAtFullSize)
                {
                    plan.OcclusionDivider = 2;
                    perRay *= 0.25;
                    rays = Fit(left / shares, perRay);
                }
                plan.OcclusionRays = Math.Clamp(rays, plan.OcclusionDivider > 1 ? LeastOcclusionRays * 4 : LeastOcclusionRays, best ? 128 : 48);
                plan.OcclusionRows = Rows(strip, request, plan.OcclusionDivider, plan.OcclusionRays, request.OcclusionWork);
                Spend(ref plan, ref left, ref shares, perRay * plan.OcclusionRays, 1.0);
            }
            // Always at the full size: a mirror shows what is missing. Its grain comes from the lights alone, so it needs the fewest.
            if (request.ReflectionWork > 0)
            {
                double perRay = pixels * request.ReflectionWork;
                plan.ReflectionRays = Math.Clamp(Fit(left / shares, perRay), 1, best ? 64 : 16);
                plan.ReflectionRows = Rows(strip, request, 1, plan.ReflectionRays, request.ReflectionWork);
                Spend(ref plan, ref left, ref shares, perRay * plan.ReflectionRays, 1.0);
            }
            if (request.LightWork > 0)
            {
                double perRay = pixels * request.LightWork;
                int rays = Fit(left, perRay);
                if (rays < LightRaysAtFullSize)
                {
                    plan.LightDivider = 2;
                    perRay *= 0.25;
                    rays = Fit(left, perRay);
                }
                plan.LightRays = Math.Clamp(rays, plan.LightDivider > 1 ? LeastLightRays * 4 : LeastLightRays, best ? 512 : 128);
                plan.LightRows = Rows(strip, request, plan.LightDivider, plan.LightRays, request.LightWork);
                Spend(ref plan, ref left, ref shares, perRay * plan.LightRays, 2.0);
            }
            return plan;
        }

        private static int Fit(double work, double perRay) => (int)Math.Min(4096.0, Math.Max(0.0, work) / perRay);

        private static void Spend(ref Plan plan, ref double left, ref double shares, double work, double share)
        {
            plan.Work += work;
            left -= work;
            shares -= share;
        }

        private static int Rows(double strip, in Request request, int divider, int rays, int work)
        {
            if (work <= 0)
            {
                return 0;
            }
            double row = (double)Math.Max(1, request.Width / divider) * rays * work;
            return Math.Clamp((int)Math.Min(int.MaxValue, strip / row), 1, Math.Max(1, request.Height / divider));
        }

        /// <summary>The path tracer's rays for one pixel. What it takes hangs on the size of the picture, so that does too.</summary>
        public static int PathRays(BasisRayTracedPhotoQuality quality, int width, int height)
        {
            if (quality == BasisRayTracedPhotoQuality.Fast)
            {
                return 0;
            }
            double pixels = Math.Max(1.0, (double)width * height);
            return Math.Clamp((int)((quality == BasisRayTracedPhotoQuality.Best ? 128e6 : 64e6) / pixels), 16, 64);
        }

        /// <summary>
        /// Between the opening of a capture and its render. <paramref name="picture"/> is false for a render that only
        /// gets the photo ready.
        /// </summary>
        public static void Begin(BasisRayTracedPhotoQuality wanted, int width, int height, bool picture)
        {
            Close();
            quality = wanted;
            request = new Request { Width = Math.Max(1, width), Height = Math.Max(1, height) };
            pathRays = 0;
            bool compute = false;
#if BASIS_HAS_GI && !UNITY_ANDROID && !UNITY_WEBGL
            BasisGlobalIlluminationSettings settings = SMModuleGlobalIlluminationURP.CapturingPhoto ? BasisGlobalIlluminationSettings.Current : null;
            if (settings != null && settings.DiffuseActive() && settings.IsExternal())
            {
                pathRays = PathRays(wanted, width, height);
                settings.photoPathRays = pathRays;
            }
            if (settings != null && settings.UsesRayTracer() && BasisGlobalIlluminationRayTracer.Instance != null && BasisGlobalIlluminationRayTracer.Instance.Ready)
            {
                compute = BasisGlobalIlluminationRayTracer.Instance.Context.Backend == UnityEngine.Rendering.UnifiedRayTracing.RayTracingBackend.Compute;
                request.LightWork = settings.DiffuseActive() && settings.IsRayTraced() ? BasisGlobalIlluminationPass.WorkPerRay(settings, false) : 0;
                request.ReflectionWork = settings.SpecularActive() && settings.IsSpecularRayTraced() ? BasisGlobalIlluminationPass.WorkPerRay(settings, true) : 0;
            }
#endif
#if BASIS_HAS_RTAO && !UNITY_ANDROID && !UNITY_WEBGL
            BasisRTAOBackend backend = BasisRTAOIntegration.CaptureBackend;
            if (BasisRTAOTracing.IsRayTraced(backend))
            {
                compute |= backend == BasisRTAOBackend.ComputeBvh;
                request.OcclusionWork = 1;
            }
#endif
            if (request.LightWork + request.ReflectionWork + request.OcclusionWork == 0)
            {
                open = picture && pathRays > 0;
                plan = default;
                plannedMs = 0.0;
                startedAt = Time.realtimeSinceStartupAsDouble;
                return;
            }

            FindRate(compute);
            plan = Share(request, picture ? wanted : BasisRayTracedPhotoQuality.Fast, BudgetMs(wanted, !BasisDeviceManagement.IsUserInDesktop()), rate);
            plannedMs = plan.Work / rate;
#if BASIS_HAS_GI && !UNITY_ANDROID && !UNITY_WEBGL
            if (request.LightWork + request.ReflectionWork > 0)
            {
                settings.photoRays = plan.LightRays;
                settings.photoReflectionRays = plan.ReflectionRays;
                settings.photoRows = plan.LightRows;
                settings.photoReflectionRows = plan.ReflectionRows;
                if (plan.LightDivider > 1)
                {
                    settings.resolution = BasisGlobalIlluminationResolution.Half;
                }
            }
#endif
#if BASIS_HAS_RTAO && !UNITY_ANDROID && !UNITY_WEBGL
            BasisRTAOFeature.PhotoRays = plan.OcclusionRays;
            BasisRTAOFeature.PhotoDivider = plan.OcclusionDivider;
            BasisRTAOFeature.PhotoRows = plan.OcclusionRows;
#endif
            open = picture;
            startedAt = Time.realtimeSinceStartupAsDouble;
        }

        /// <summary>After the render, whatever came of it. The settings go back with the capture itself.</summary>
        public static void Close()
        {
#if BASIS_HAS_GI && !UNITY_ANDROID && !UNITY_WEBGL
            BasisGlobalIlluminationSettings.Current.ClearPhoto();
#endif
#if BASIS_HAS_RTAO && !UNITY_ANDROID && !UNITY_WEBGL
            BasisRTAOFeature.PhotoRays = BasisRTAOFeature.PhotoDivider = BasisRTAOFeature.PhotoRows = 0;
#endif
        }

        /// <summary>Once the picture has come back from the graphics card, which is when it is known how long all of it took.</summary>
        public static void Finished()
        {
            if (!open)
            {
                return;
            }
            open = false;
            double took = Math.Max(1.0, (Time.realtimeSinceStartupAsDouble - startedAt) * 1000.0);
            bool traced = plan.Work > 0.0;
            string text = $"Ray traced photo, {quality}, {request.Width}x{request.Height}:";
            if (request.LightWork > 0)
            {
                text += $" light {(plan.LightRays > 0 ? plan.LightRays : LeastLightRays)} rays{(plan.LightDivider > 1 ? " at half the size" : "")},";
            }
            if (request.ReflectionWork > 0)
            {
                text += $" reflections {Math.Max(1, plan.ReflectionRays)} rays,";
            }
            if (request.OcclusionWork > 0)
            {
                text += $" occlusion {(plan.OcclusionRays > 0 ? plan.OcclusionRays : LeastOcclusionRays)} rays{(plan.OcclusionDivider > 1 ? " at half the size" : "")},";
            }
            if (pathRays > 0)
            {
                text += $" path tracer {pathRays} rays,";
            }
            text += $" {took:0} ms with drawing and reading back";
            if (traced)
            {
                text += $", {plannedMs:0} ms expected from {(rateFromPhoto ? "the last photo" : "the live view")}, limit {BudgetMs(quality, !BasisDeviceManagement.IsUserInDesktop()):0} ms";
                rate = Math.Clamp(Math.Clamp(plan.Work / took, rate * 0.25, rate * 4.0), SlowestRate, FastestRate);
                rateFromPhoto = true;
            }
            BasisDebug.Log(text + ".", BasisDebug.LogTag.Camera);
        }

        private static void FindRate(bool compute)
        {
            string world = SceneManager.GetActiveScene().path;
            if (rateFromPhoto && string.Equals(rateWorld, world, StringComparison.Ordinal))
            {
                return;
            }
            rateWorld = world;
            rateFromPhoto = false;
            double rays = 0.0;
#if BASIS_HAS_GI && !UNITY_ANDROID && !UNITY_WEBGL
            rays += BasisGlobalIlluminationPass.RaysPerFrame;
#endif
#if BASIS_HAS_RTAO && !UNITY_ANDROID && !UNITY_WEBGL
            rays += BasisRTAOPass.RaysPerFrame;
#endif
            double milliseconds = GraphicsMilliseconds();
            // The rest of the frame is in the milliseconds too, so this is on the slow side by itself.
            rate = Math.Clamp(rays > 0.0 && milliseconds > 0.0 ? rays / milliseconds : compute ? UnknownComputeRate : UnknownRate, SlowestRate, FastestRate);
        }

        private static double GraphicsMilliseconds()
        {
            FrameTimingManager.CaptureFrameTimings();
            uint count = FrameTimingManager.GetLatestTimings((uint)timings.Length, timings);
            for (int index = 0; index < count; index++)
            {
                if (timings[index].gpuFrameTime > 0.0)
                {
                    return timings[index].gpuFrameTime;
                }
            }
            return 0.0;
        }
    }
}
