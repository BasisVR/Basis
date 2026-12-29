using System;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using UnityEngine;
using static Basis.Scripts.LayeredControl.Tests.MC;
using Debug = UnityEngine.Debug;

namespace Basis.Scripts.LayeredControl.Tests
{
    /// Not a correctness test: measures what the registry costs per frame when many properties are driven, and prints it
    /// (look for "[stress]" in the log). Run with the filter Basis.Scripts.LayeredControl.Tests.StressTests.
    [Category("Stress")]
    public class StressTests : LayeredControlFixture
    {
        private const int Warmup = 10;
        private const int Frames = 200;

        private sealed class Driven
        {
            public ControlLayer low, high;
        }

        /// Registers two layers per target property (like two Vixxy controls), then drives them for a number of frames.
        private void Run(string name, IList<Component> targets, Func<ControlledAccessor[]> path, Func<int, float, object> valueFor, float changingShare)
        {
            var layered = BasisLayeredControl.GetOrCreate(Go.GetComponent<LayeredControlTestTarget>());
            var driven = new List<Driven>();
            for (var i = 0; i < targets.Count; i++)
            {
                var accessors = path();
                driven.Add(new Driven
                {
                    low = layered.Register(targets[i], accessors, 1, ControlValue.From(valueFor(i, 0f))),
                    high = layered.Register(targets[i], accessors, 0),
                });
            }

            var changing = Math.Max(1, (int)(driven.Count * changingShare));
            var watch = new Stopwatch();
            var allocated = 0L;
            var ticks = 0L;
            for (var frame = 0; frame < Warmup + Frames; frame++)
            {
                var t = (frame % 100) / 100f;
                var before = GC.GetAllocatedBytesForCurrentThread();
                watch.Restart();
                // The controls' side: a Vixxy control sets its layers when its value moves.
                for (var i = 0; i < changing; i++)
                {
                    driven[i].high.Set(valueFor(i, t), 0.5f + 0.5f * t);
                    driven[i].low.Set(valueFor(i, t * 0.5f), 1f);
                }
                // LayeredControl's side.
                BasisLayeredControl.SimulateAll();
                watch.Stop();
                if (frame < Warmup) continue;
                ticks += watch.ElapsedTicks;
                allocated += GC.GetAllocatedBytesForCurrentThread() - before;
            }

            var ms = ticks * 1000.0 / Stopwatch.Frequency / Frames;
            Debug.Log($"[stress] {name}: {driven.Count} properties x2 layers, {changing} changing per frame: {ms:F3} ms/frame, {allocated / Frames} bytes allocated/frame, {ms * 1000.0 / changing:F2} us per changing property");
        }

        private List<Component> Fields(int count)
        {
            var list = new List<Component>();
            for (var i = 0; i < count; i++)
            {
                var go = new GameObject("T" + i);
                go.transform.SetParent(Go.transform);
                list.Add(go.AddComponent<LayeredControlTestTarget>());
            }
            return list;
        }

        [Test]
        public void Floats_2000_AllChanging() => Run("float field", Fields(2000), () => new[] { F("f") }, (i, t) => t * 10f, 1f);

        [Test]
        public void Floats_2000_OnePercentChanging() => Run("float field", Fields(2000), () => new[] { F("f") }, (i, t) => t * 10f, 0.01f);

        [Test]
        public void Vector3Component_500_AllChanging() => Run("Vector3.x through a field", Fields(500), () => new[] { F("v3"), F("x") }, (i, t) => t * 3f, 1f);

        [Test]
        public void BlendShapes_100_AllChanging()
        {
            var list = new List<Component>();
            for (var i = 0; i < 100; i++)
            {
                var go = new GameObject("S" + i);
                go.transform.SetParent(Go.transform);
                var mesh = new Mesh { name = "M" + i };
                ToDestroy.Add(mesh);
                mesh.vertices = new[] { Vector3.zero, Vector3.right, Vector3.up };
                mesh.triangles = new[] { 0, 1, 2 };
                for (var s = 0; s < 8; s++) mesh.AddBlendShapeFrame("Shape" + s, 100f, new[] { Vector3.up, Vector3.up, Vector3.up }, null, null);
                var smr = go.AddComponent<SkinnedMeshRenderer>();
                smr.sharedMesh = mesh;
                list.Add(smr);
            }
            Run("blend shape", list, () => new[] { B("Shape5") }, (i, t) => t * 100f, 1f);
        }

        [Test]
        public void ShaderProperty_100_AllChanging()
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            Assert.IsNotNull(shader, "URP Lit shader not found");
            var list = new List<Component>();
            for (var i = 0; i < 100; i++)
            {
                var go = new GameObject("R" + i);
                go.transform.SetParent(Go.transform);
                go.AddComponent<MeshFilter>();
                var renderer = go.AddComponent<MeshRenderer>();
                var material = new Material(shader);
                ToDestroy.Add(material);
                renderer.sharedMaterial = material;
                list.Add(renderer);
            }
            Run("shader float on renderer", list, () => new[] { S("_Smoothness") }, (i, t) => t, 1f);
        }

        // ---------- where does a property's time go? (each step alone, 500 properties x 60 frames, median of 9) ----------

        // Noise (GC, other processes) only ever adds time, so the best of many batches is the number to compare.
        private static double Median(System.Func<double> run)
        {
            var results = new List<double>();
            for (var i = 0; i < 15; i++)
            {
                GC.Collect();
                results.Add(run());
            }
            results.Sort();
            return results[0];
        }

        [Test]
        public void Breakdown_PerPropertyStepsInNanoseconds()
        {
            const int count = 500, frames = 60;
            var transforms = new List<Transform>();
            var layers = new List<ControlLayer>();
            var layered = BasisLayeredControl.GetOrCreate(Go.GetComponent<LayeredControlTestTarget>());
            for (var i = 0; i < count; i++)
            {
                var go = new GameObject("B" + i);
                go.transform.SetParent(Go.transform);
                transforms.Add(go.transform);
                layers.Add(layered.Register(go.transform, new[] { P("localScale") }, 0, ControlValue.From(Vector3.one)));
            }
            layered.Apply();
            var watch = new Stopwatch();
            var frame = 0;
            double Ns(long ticks) => ticks * 1e9 / Stopwatch.Frequency / (count * (double)frames);
            Vector3 V(int f) => Vector3.one * (1 + (f % 100) / 100f);

            // a. a layer's Set with a changed value
            var set = Median(() =>
            {
                watch.Restart();
                for (var f = 0; f < frames; f++) { var v = V(frame++); foreach (var l in layers) l.Set(v, 1f); }
                watch.Stop();
                return Ns(watch.ElapsedTicks);
            });
            layered.Apply();

            // b. Set + SimulateAll (the whole path)
            var whole = Median(() =>
            {
                watch.Restart();
                for (var f = 0; f < frames; f++)
                {
                    var v = V(frame++);
                    foreach (var l in layers) l.Set(v, 1f);
                    BasisLayeredControl.SimulateAll();
                }
                watch.Stop();
                return Ns(watch.ElapsedTicks);
            });

            // c. the same Set again (value unchanged): the cost of a no-op Set
            foreach (var l in layers) l.Set(V(5), 1f);
            layered.Apply();
            var noop = Median(() =>
            {
                var v = V(5);
                watch.Restart();
                for (var f = 0; f < frames; f++) foreach (var l in layers) l.Set(v, 1f);
                watch.Stop();
                return Ns(watch.ElapsedTicks);
            });

            // d. the reflection write alone, through a baked plan
            var step = P("localScale");
            var plans = new LayeredControlReflection.StepPlan[count];
            var write = Median(() =>
            {
                watch.Restart();
                for (var f = 0; f < frames; f++)
                {
                    object v = V(frame++);
                    for (var i = 0; i < count; i++) LayeredControlReflection.WriteMember(transforms[i], step, v, ref plans[i]);
                }
                watch.Stop();
                return Ns(watch.ElapsedTicks);
            });

            // e. the Unity setter alone
            var floor = Median(() =>
            {
                watch.Restart();
                for (var f = 0; f < frames; f++) { var v = V(frame++); foreach (var t in transforms) t.localScale = v; }
                watch.Stop();
                return Ns(watch.ElapsedTicks);
            });

            Debug.Log($"[stress] breakdown (ns per property, best of 15 batches): Set changed {set:F0}; Set + SimulateAll {whole:F0} (so SimulateAll {whole - set:F0}); no-op Set {noop:F0}; reflection write via plan {write:F0}; Unity setter alone {floor:F0}");
        }
    }
}
