using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace Basis.Scripts.LayeredControl
{
    [Serializable]
    public class ControlledProperty
    {
        public Component target;
        public List<ControlledAccessor> accessor = new List<ControlledAccessor>();
        /// Most priority first. Each override is a layer over everything below it; initialValue is the bottom.
        public List<ControlledOverride> overrides = new List<ControlledOverride>();
        public ControlValue initialValue;
        /// How values are interpolated, between layers and inside Mix. See ControlledInterpolation.
        public ControlledInterpolation interpolation = ControlledInterpolation.Recommended;

        // --- Evaluation cache (not serialized) ---
        // _layers[i] mirrors overrides[i] (opacity, value, nested Mix items) as of the last run.
        // _resolved[i] = the value produced by overrides[i..] over initialValue; _resolved[count] = initialValue.
        [NonSerialized] private bool _evaluated;
        [NonSerialized] private OverrideNode[] _layers;
        [NonSerialized] private LayeredValue[] _resolved;
        [NonSerialized] private LayeredValue _initialValue;
        [NonSerialized] private ControlledInterpolation _evaluatedInterpolation;
        // Deepest layer whose _resolved entry is stale because a fully opaque layer above it masked a change.
        [NonSerialized] private int _staleDeepest = -1;
        [NonSerialized] private bool _hasWritten;
        [NonSerialized] private LayeredValue _written;
        // A failure is logged once, not on every frame that retries it (Invalidate allows it again).
        [NonSerialized] private bool _warned;
        // Diagnostics: layers resolved and Mix lists averaged since creation (lets tests check what was skipped).
        [NonSerialized] public int LayerEvaluations;
        [NonSerialized] public int MixEvaluations;
        // Material slots: the instance Unity made of the resolved material for this property's slot, and its source.
        [NonSerialized] public Material MaterialCopy;
        [NonSerialized] private Material _materialCopySource;
        // ShaderProperty on a whole Renderer: its own material instances (made once).
        [NonSerialized] private Renderer _instancesRenderer;
        [NonSerialized] private Material[] _instances;
        // Every material instance Unity made because this property read renderer.materials / renderer.material (the ones put in a slot
        // by a swap are in MaterialCopy instead). Kept until the end: one that a swap took out of its slot can be the value to put back.
        [NonSerialized] private List<Material> _madeInstances;
        [NonSerialized] private List<Material> _scratch;
        // Baked accessor steps, one per accessor step (see LayeredControlReflection.StepPlan). Reading and writing a step can
        // use different members (renderer.materials is written through sharedMaterials), so each has its own.
        [NonSerialized] private LayeredControlReflection.StepPlan[] _readPlans;
        [NonSerialized] private LayeredControlReflection.StepPlan[] _writePlans;

        /// True while the owning BasisLayeredControl has this property in its list of properties to check (one entry at most).
        [NonSerialized] public bool QueuedForApply;

        /// What was last written to the target (for the inspector); false if nothing was written since the last Invalidate.
        public bool TryGetLastWritten(out object written)
        {
            written = _written.Boxed();
            return _hasWritten;
        }

        /// True if the last write of this property put a (new) material copy into a renderer's material slot.
        [NonSerialized] public bool ReplacedMaterialSlot;

        /// Resolves the overrides from scratch and writes the result to the component, unconditionally.
        public void Apply()
        {
            TryApply();
        }

        /// Apply(), returning false if the value could not be written (a warning is logged).
        public bool TryApply()
        {
            try
            {
                Evaluate();
            }
            catch (Exception e)
            {
                Warn(e.Message);
                return false;
            }
            return Write(_resolved[0]);
        }

        /// Re-evaluates only if an override (or initialValue) changed in a way that can affect the result,
        /// recomputes only the layers above the deepest change, and writes only if the result differs
        /// from the value last written. Returns true if the component was written.
        public bool ApplyIfChanged()
        {
            try
            {
                return ApplyIfChangedUnchecked();
            }
            catch (Exception e)
            {
                Warn(e.Message);
                _evaluated = false;
                return false;
            }
        }

        private bool ApplyIfChangedUnchecked()
        {
            var count = overrides != null ? overrides.Count : 0;
            if (!_evaluated || _layers.Length != count || _evaluatedInterpolation != interpolation)
            {
                Evaluate();
                return WriteIfDifferent(_resolved[0]);
            }

            // 0. A fully opaque layer on top hides all the others, so only that one is checked. The snapshot of the others stays as it is:
            //    whatever changed in them is found below, once the top layer stops hiding them.
            if (count > 0 && _layers[0].weight >= 1f && _layers[0].type == ControlledOverrideType.Single && IsOpaqueSingle(overrides[0]))
            {
                if (!_layers[0].Sync(overrides[0], 0, out _)) return false;
                LayerEvaluations++;
                _resolved[0] = _layers[0].value;
                return WriteIfDifferent(_resolved[0]);
            }

            // 1. Find the layers that changed in a way that matters, and update the snapshot.
            var first = -1;
            var last = -1;
            for (var i = 0; i < count; i++)
            {
                var valueChanged = _layers[i].Sync(overrides[i], 0, out var opacityChanged);
                if (!opacityChanged && !valueChanged) continue;

                // A new value on a layer that stays at opacity 0 has no impact.
                if (!opacityChanged && _layers[i].weight <= 0f) continue;

                if (first < 0) first = i;
                last = i;
            }
            // Compared without boxing: the base value is boxed again only when it changed.
            var initialChanged = initialValue == null ? !_initialValue.IsNull : !initialValue.Matches(_initialValue);
            if (initialChanged)
            {
                var initial = initialValue?.ToLayered() ?? LayeredValue.Null;
                _initialValue = initial;
                _resolved[count] = initial;
                if (first < 0) first = count;
                last = count;
            }
            if (first < 0) return false;

            // 2. A fully opaque layer above every change masks it: nothing to recalculate.
            //    The layers below it are now stale and get recomputed once that layer stops masking them.
            for (var j = 0; j < first; j++)
            {
                if (_layers[j].weight >= 1f)
                {
                    _staleDeepest = Math.Max(_staleDeepest, Math.Min(last, count - 1));
                    return false;
                }
            }

            // 3. Recompute from the deepest change upwards. Above the first change, every layer is
            //    unchanged, so once a layer resolves to the same value as before, the rest are too.
            var from = Math.Min(Math.Max(last, _staleDeepest), count - 1);
            _staleDeepest = -1;
            for (var i = from; i >= 0; i--)
            {
                var resolved = ResolveLayer(i, _resolved[i + 1]);
                var same = resolved.Equals(_resolved[i]);
                _resolved[i] = resolved;
                if (same && i <= first) break;
            }

            return WriteIfDifferent(_resolved[0]);
        }

        private static bool IsOpaqueSingle(ControlledOverride layer) => layer != null && layer.type == ControlledOverrideType.Single && layer.opacity >= 1f;

        /// Forgets the evaluation cache and the last written value; the next ApplyIfChanged starts over.
        public void Invalidate()
        {
            _evaluated = false;
            _hasWritten = false;
            _written = default;
            _warned = false;
        }

        private void Evaluate()
        {
            _evaluated = false;
            var count = overrides != null ? overrides.Count : 0;
            _layers = new OverrideNode[count];
            _resolved = new LayeredValue[count + 1];
            _initialValue = initialValue?.ToLayered() ?? LayeredValue.Null;
            _evaluatedInterpolation = interpolation;
            _resolved[count] = _initialValue;
            _staleDeepest = -1;
            for (var i = 0; i < count; i++)
            {
                _layers[i] = new OverrideNode();
                _layers[i].Sync(overrides[i], 0, out _);
            }
            for (var i = count - 1; i >= 0; i--)
            {
                _resolved[i] = ResolveLayer(i, _resolved[i + 1]);
            }
            _evaluated = true;
        }

        private LayeredValue ResolveLayer(int i, in LayeredValue below)
        {
            LayerEvaluations++;
            var layer = _layers[i];
            if (layer.weight <= 0f) return below;
            if (!TryEffective(layer, 0, out var value)) return below;
            if (layer.weight >= 1f) return value;
            return LayeredControlInterpolation.Interpolate(below, value, layer.weight, interpolation);
        }

        /// The value an override contributes: its value (Single) or the weighted average of its list (Mix).
        /// False for a Mix whose list gives nothing.
        private bool TryEffective(OverrideNode node, int depth, out LayeredValue value)
        {
            if (node.type == ControlledOverrideType.Single)
            {
                value = node.value;
                return true;
            }
            if (node.dirty)
            {
                node.hasEffective = TryWeightedAverage(node.children, depth, out node.effective);
                node.dirty = false;
            }
            value = node.effective;
            return node.hasEffective;
        }

        /// Weighted average of the items of a Mix. Weights are the items' opacities clamped to [0, 1] and
        /// normalized by their sum; if the sum is 0, the first item wins. Items of weight 0 are not evaluated.
        /// Values that cannot be averaged (e.g. strings, booleans, references) go to the heaviest item.
        private bool TryWeightedAverage(OverrideNode[] items, int depth, out LayeredValue average)
        {
            if (depth > OverrideNode.MaxMixDepth) throw new InvalidOperationException($"Mix nested deeper than {OverrideNode.MaxMixDepth} (does a Mix contain itself?)");
            MixEvaluations++;

            average = default;
            if (items == null || items.Length == 0) return false;

            var totalWeight = 0f;
            foreach (var item in items) totalWeight += item.weight;
            if (totalWeight <= 0f) return TryEffective(items[0], depth + 1, out average);

            var included = 0f;
            var numeric = true;
            var anyFloat = false;
            var anyDouble = false;
            var sum = 0.0;
            var averageable = true;
            var hasRunning = false;
            LayeredValue running = default;
            LayeredValue heaviest = default;
            var heaviestWeight = -1f;

            foreach (var item in items)
            {
                var w = item.weight;
                if (w <= 0f) continue;
                if (!TryEffective(item, depth + 1, out var v)) continue; // an empty nested Mix contributes nothing

                included += w;
                if (w > heaviestWeight)
                {
                    heaviest = v;
                    heaviestWeight = w;
                }

                if (numeric && v.IsNumber)
                {
                    sum += v.Number * w;
                    anyFloat |= v.Type == ControlValueType.Float;
                    anyDouble |= v.Type == ControlValueType.Double;
                }
                else
                {
                    numeric = false;
                }

                if (averageable)
                {
                    // Running average: folding in item k with t = w_k / (w_0 + ... + w_k) gives the weighted mean.
                    if (!hasRunning)
                    {
                        running = v;
                        hasRunning = true;
                    }
                    else if (LayeredControlInterpolation.TryLerp(running, v, w / included, interpolation, out var next)) running = next;
                    else averageable = false;
                }
            }

            if (included <= 0f) return false;
            if (numeric)
            {
                var mean = sum / included;
                if (anyDouble) average = LayeredValue.Of(mean);
                else if (anyFloat) average = LayeredValue.Of((float)mean);
                else average = LayeredValue.Of(Convert.ToInt32(Math.Round(mean, MidpointRounding.AwayFromZero)));
                return true;
            }
            average = averageable ? running : heaviest;
            return true;
        }

        private bool WriteIfDifferent(in LayeredValue value)
        {
            if (!_hasWritten)
            {
                // First run: we never wrote, so compare against what the component currently holds.
                // (Not for a material slot: the slot must receive our copy, not keep the source material.)
                if (!TryGetMaterialSlot(out _, out _) && TryReadCurrent(out var current) && Equals(current, value.Boxed()))
                {
                    _hasWritten = true;
                    _written = value;
                    return false;
                }
            }
            else if (value.Equals(_written))
            {
                return false;
            }
            return Write(value);
        }

        private bool Write(in LayeredValue value)
        {
            if (target == null) { Warn("target is null"); return false; }
            if (accessor == null || accessor.Count == 0) { Warn("accessor is empty"); return false; }

            ReplacedMaterialSlot = false;
            try
            {
                // Face tracking changes many blend shapes every frame: they skip the steps that only concern the other accessors.
                if (value.IsNumber && accessor.Count == 1 && accessor[0].type == ControlledAccessorType.BlendShape && target is SkinnedMeshRenderer smr)
                {
                    LayeredControlReflection.WriteBlendShape(smr, accessor[0], (float)value.Number, ref WritePlan(0));
                    _hasWritten = true;
                    _written = value;
                    return true;
                }

                var toWrite = value;
                var isSlot = TryGetMaterialSlot(out _, out _);
                if (isSlot && value.Reference is Material source)
                {
                    // Never leave the source itself in the slot: the slot gets Unity's per-renderer instance of it.
                    if (MaterialCopy == null || _materialCopySource != source)
                    {
                        var copy = CreateMaterialCopy(source);
                        ReleaseMaterialCopy();
                        MaterialCopy = copy;
                        _materialCopySource = source;
                    }
                    else
                    {
                        SetAt(target, 0, LayeredValue.Of(MaterialCopy));
                    }
                    ReplacedMaterialSlot = true;
                }
                else
                {
                    SetAt(target, 0, toWrite);
                    if (isSlot)
                    {
                        // The slot now holds something else (e.g. null): our copy is no longer used.
                        ReleaseMaterialCopy();
                        ReplacedMaterialSlot = true;
                    }
                }
                _hasWritten = true;
                _written = value;
                return true;
            }
            catch (Exception e)
            {
                Warn((e as TargetInvocationException)?.InnerException?.Message ?? e.Message);
                return false;
            }
        }

        /// Puts source in this property's material slot, then reads renderer.materials / renderer.material so that
        /// Unity replaces it right away with its own per-renderer instance, and returns that instance.
        /// (Unity re-instantiates on any renderer.materials read every material it did not instantiate itself,
        /// so its own instance is the only kind of copy that stays in the slot.)
        private Material CreateMaterialCopy(Material source)
        {
            TryGetMaterialSlot(out var renderer, out var slot);
            SetAt(target, 0, LayeredValue.Of(source));
            return accessor[0].name == "material" ? renderer.material : renderer.materials[slot];
        }

        /// Writes the current resolved value again, even if it was already written (re-evaluating first if
        /// overrides changed). Used after the material slot this property acts inside was given a new copy.
        public bool Reapply() => Reapply(false);

        /// Reapply(), but does nothing more than ApplyIfChanged() when no layer applies: the base value was read from the previous
        /// materials, and a new material keeps its own.
        public bool ReapplyIfAnyLayerApplies() => Reapply(true);

        private bool Reapply(bool onlyIfAnyLayerApplies)
        {
            try
            {
                if (ApplyIfChangedUnchecked()) return true;
            }
            catch (Exception e)
            {
                Warn(e.Message);
                _evaluated = false;
                return false;
            }
            if (onlyIfAnyLayerApplies && !AnyLayerApplies()) return false;
            return Write(_resolved[0]);
        }

        private bool AnyLayerApplies()
        {
            foreach (var layer in _layers) if (layer.weight > 0f) return true;
            return false;
        }

        /// True if this property is a ShaderProperty of the whole renderer, which is set on every material that has it.
        public bool ActsOnEveryMaterialOf(Renderer renderer)
        {
            return accessor != null && accessor.Count == 1 && accessor[0] != null
                && accessor[0].type == ControlledAccessorType.ShaderProperty && target as Renderer == renderer;
        }

        /// True if this property's path is exactly a renderer material slot: materials[i] (slot i), or material (slot 0).
        public bool TryGetMaterialSlot(out Renderer renderer, out int slot)
        {
            return TryGetMaterialSlotPrefix(out renderer, out slot, out var length) && length == accessor.Count;
        }

        /// True if this property's path goes through the given material slot and then further into the material
        /// (e.g. materials[2].color).
        public bool ActsInsideMaterialSlot(Renderer renderer, int slot)
        {
            return TryGetMaterialSlotPrefix(out var r, out var s, out var length)
                && length < accessor.Count && r == renderer && s == slot;
        }

        private bool TryGetMaterialSlotPrefix(out Renderer renderer, out int slot, out int length)
        {
            renderer = null;
            slot = 0;
            length = 0;
            // The accessor is checked first, as comparing a component to null asks Unity.
            if (accessor == null || accessor.Count == 0) return false;
            var first = accessor[0];
            if (first == null || first.type != ControlledAccessorType.Property) return false;
            renderer = target as Renderer;
            if (renderer == null) return false;
            switch (first.name)
            {
                case "material":
                    length = 1;
                    return true;
                case "materials":
                    if (accessor.Count < 2 || accessor[1] == null || accessor[1].type != ControlledAccessorType.Index) return false;
                    slot = accessor[1].index;
                    length = 2;
                    return true;
                default:
                    return false;
            }
        }

        /// Destroys the material instance this property put in its material slot, if any.
        /// (Unity does not destroy an instance it made when it is replaced in the slot.)
        public void ReleaseMaterialCopy()
        {
            if (MaterialCopy != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(MaterialCopy);
                else UnityEngine.Object.DestroyImmediate(MaterialCopy);
            }
            MaterialCopy = null;
            _materialCopySource = null;
        }

        /// The value the component holds now, as a ControlValue; null if it cannot be read or is not a supported type.
        public ControlValue CaptureCurrentValue()
        {
            if (!TryReadCurrent(out var current)) return null;
            try { return ControlValue.From(current); }
            catch (ArgumentException) { return null; }
        }

        private bool TryReadCurrent(out object current)
        {
            current = null;
            if (target == null || accessor == null || accessor.Count == 0) return false;
            try
            {
                object node = target;
                var steps = accessor.Count;
                for (var depth = 0; depth < steps; depth++)
                {
                    if (node == null) return false;
                    node = ReadStep(node, depth);
                }
                current = node;
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }
        // Sets the value at accessor[depth..] inside container. Returns true if container itself was modified
        // (one of its fields, properties or elements was assigned), as opposed to an object it references.
        private bool SetAt(object container, int depth, in LayeredValue value)
        {
            if (container == null) throw new InvalidOperationException($"null reached at accessor {depth}");

            var step = accessor[depth];
            if (depth == accessor.Count - 1)
            {
                if (step.type == ControlledAccessorType.ShaderProperty && container is Renderer renderer)
                {
                    WriteShaderOnRenderer(renderer, step, depth, value);
                    return true;
                }
                LayeredControlReflection.ThrowIfSharedMaterials(container, step);
                LayeredControlReflection.WriteMember(container, LayeredControlReflection.WriteStep(container, step), value, ref WritePlan(depth));
                return true;
            }

            var child = ReadStep(container, depth);
            var childModified = SetAt(child, depth + 1, value);
            if (!childModified) return false;

            // The child was a copy and must be stored back: a boxed value type (e.g. transform.position),
            // or an array returned by a property getter (e.g. renderer.materials returns a new array).
            var isCopy = child.GetType().IsValueType || (child is Array && step.type == ControlledAccessorType.Property);
            if (!isCopy) return false;
            LayeredControlReflection.WriteMember(container, LayeredControlReflection.WriteStep(container, step), child, ref WritePlan(depth));
            return true;
        }
        /// Sets a shader property on every material slot of the renderer that has it, on the renderer's own instances.
        private void WriteShaderOnRenderer(Renderer renderer, ControlledAccessor step, int depth, in LayeredValue value)
        {
            var plan = LayeredControlReflection.PlanFor(ref WritePlan(depth), renderer, step);
            var instances = RendererInstances(renderer);
            var found = false;
            foreach (var material in instances)
            {
                if (!LayeredControlReflection.HasShaderProperty(material, plan)) continue;
                LayeredControlReflection.SetShaderValue(material, plan, value);
                found = true;
            }
            if (!found) throw new InvalidOperationException($"no material of renderer '{renderer.name}' has shader property '{step.name}'");
        }

        /// The renderer's per-renderer material instances. Made once (reading renderer.materials makes Unity instantiate
        /// them) and kept while the renderer's materials stay the same.
        private Material[] RendererInstances(Renderer renderer)
        {
            if (_instancesRenderer == renderer && _instances != null && InstancesAreCurrent(renderer)) return _instances;

            var before = renderer.sharedMaterials;
            _instances = renderer.materials;
            _instancesRenderer = renderer;
            RememberMadeInstances(before, renderer);
            return _instances;
        }

        /// Unity swapped an instance into every slot that did not hold one: it did not exist before, so we are the one who has to destroy it.
        private void RememberMadeInstances(Material[] before, Renderer renderer)
        {
            _scratch ??= new List<Material>();
            renderer.GetSharedMaterials(_scratch);
            var count = Math.Min(before.Length, _scratch.Count);
            for (var i = 0; i < count; i++)
            {
                if (ReferenceEquals(before[i], _scratch[i])) continue;
                (_madeInstances ??= new List<Material>()).Add(_scratch[i]);
            }
        }

        private bool InstancesAreCurrent(Renderer renderer)
        {
            _scratch ??= new List<Material>();
            renderer.GetSharedMaterials(_scratch);
            var count = _instances.Length;
            if (_scratch.Count != count) return false;
            for (var i = 0; i < count; i++)
            {
                if (_instances[i] == null || !ReferenceEquals(_scratch[i], _instances[i])) return false;
            }
            return true;
        }

        /// Destroys the renderer material instances that exist because of this property, other than the one a swap put in its slot.
        public void ReleaseRendererInstances()
        {
            if (_madeInstances != null)
            {
                foreach (var instance in _madeInstances)
                {
                    if (instance == null) continue;
                    if (Application.isPlaying) UnityEngine.Object.Destroy(instance);
                    else UnityEngine.Object.DestroyImmediate(instance);
                }
            }
            _instancesRenderer = null;
            _instances = null;
            _madeInstances = null;
        }

        /// Reads accessor[depth] from container.
        private object ReadStep(object container, int depth)
        {
            var step = accessor[depth];
            LayeredControlReflection.ThrowIfSharedMaterials(container, step);
            if (container is Renderer renderer && step.type == ControlledAccessorType.Property && (step.name == "materials" || step.name == "material"))
            {
                var before = renderer.sharedMaterials;
                var materials = LayeredControlReflection.Read(container, step, ref ReadPlan(depth));
                RememberMadeInstances(before, renderer);
                return materials;
            }
            return LayeredControlReflection.Read(container, step, ref ReadPlan(depth));
        }

        // The plan slots follow the accessor: when steps are added or removed, they start over.
        private ref LayeredControlReflection.StepPlan ReadPlan(int depth)
        {
            if (_readPlans == null || _readPlans.Length != accessor.Count) _readPlans = new LayeredControlReflection.StepPlan[accessor.Count];
            return ref _readPlans[depth];
        }

        private ref LayeredControlReflection.StepPlan WritePlan(int depth)
        {
            if (_writePlans == null || _writePlans.Length != accessor.Count) _writePlans = new LayeredControlReflection.StepPlan[accessor.Count];
            return ref _writePlans[depth];
        }

        private void Warn(string message)
        {
            if (_warned) return;
            _warned = true;
            BasisDebug.LogWarning($"[BasisLayeredControl] Apply failed on {(target != null ? target.GetType().Name : "null")}: {message}", BasisDebug.LogTag.Avatar);
        }
    }
}
