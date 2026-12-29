using System;
using System.Collections.Generic;
using Basis.Scripts.BasisSdk;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Basis.Scripts.LayeredControl
{
    /// Resolves what several controls want to do to the same property: each control registers a layer with a priority,
    /// and the highest priority layer that is not transparent wins (see ControlledOverride for the layer rules).
    ///
    /// Usage from a control: <c>var layered = BasisLayeredControl.GetOrCreate(this);</c>, then
    /// <c>var layer = layered.Register(target, path, priority);</c>, <c>layer.Set(value, opacity);</c>, <c>layer.Release();</c>.
    /// Layers set at runtime are applied by <see cref="SimulateAll"/>, which the comms update driver runs right after
    /// the Vixxy orchestrators; <see cref="Apply"/> applies right away.
    [AutoStaticsCleanup]
    public partial class BasisLayeredControl : MonoBehaviour
    {
        /// Authored properties (serialized). Runtime layers use properties of their own that are never serialized.
        public List<ControlledProperty> properties = new List<ControlledProperty>();

        /// The properties made by Register that are not authored ones. Not serialized.
        [NonSerialized] public readonly List<ControlledProperty> RuntimeProperties = new List<ControlledProperty>();
        [NonSerialized] private readonly Dictionary<(Component, string), ControlledProperty> _registry = new Dictionary<(Component, string), ControlledProperty>();
        // Something to apply at the next SimulateAll. _dirtyAll: every property must be checked (properties were edited by hand);
        // otherwise only the properties in _dirtyProperties, which the layers put there when they change.
        [NonSerialized] private bool _dirty;
        [NonSerialized] private bool _dirtyAll;
        [NonSerialized] private List<ControlledProperty> _dirtyProperties = new List<ControlledProperty>();
        [NonSerialized] private List<ControlledProperty> _dirtyScratch = new List<ControlledProperty>();

        private static readonly List<BasisLayeredControl> Active = new List<BasisLayeredControl>();
        // The array SimulateAll walks, rebuilt only when Active changed: an apply may enable or disable components.
        private static BasisLayeredControl[] _tick = Array.Empty<BasisLayeredControl>();
        private static int _tickCount;
        private static bool _tickDirty;

        [NonSerialized] private bool _isListed;
        [NonSerialized] private bool _applyFailureLogged;
        [NonSerialized] private List<ControlledProperty> _swapped;

        /// The shared BasisLayeredControl of the avatar that caller belongs to (on the avatar's GameObject), added if missing.
        /// Outside an avatar, the one on the caller's own GameObject. An authored BasisLayeredControl on that object is the one returned.
        public static BasisLayeredControl GetOrCreate(Component caller)
        {
            if (caller == null) throw new ArgumentNullException(nameof(caller));
            var avatar = caller.GetComponentInParent<BasisAvatar>(true);
            var host = avatar != null ? avatar.gameObject : caller.gameObject;
            return host.TryGetComponent<BasisLayeredControl>(out var existing) ? existing : host.AddComponent<BasisLayeredControl>();
        }

        /// Adds a layer over the property reached by path from target. A control that registers several layers on the
        /// same (target, path) shares one property with every other control. Lower priority number = higher priority; equal
        /// priorities: first registered wins. Runtime layers sit above the overrides of an authored property on the same (target, path), which they share. The layer starts transparent (opacity 0),
        /// and the property's base value (what it falls back to when no layer applies) is baseValueIfNew, or the value it holds now, the first time anyone registers it.
        /// owner is only shown by the inspector, to tell which component a layer belongs to.
        public ControlLayer Register(Component target, IList<ControlledAccessor> path, int priority = 0, ControlValue baseValueIfNew = null, UnityEngine.Object owner = null)
        {
            if (target == null) throw new ArgumentNullException(nameof(target));
            if (path == null || path.Count == 0) throw new ArgumentException("path is empty", nameof(path));

            var key = (target, LayeredControlReflection.PathKey(path));
            if (!_registry.TryGetValue(key, out var property))
            {
                property = FindAuthored(target, key.Item2);
                if (property == null)
                {
                    property = new ControlledProperty { target = target, accessor = new List<ControlledAccessor>(path) };
                    property.initialValue = baseValueIfNew ?? property.CaptureCurrentValue();
                    RuntimeProperties.Add(property);
                }
                _registry.Add(key, property);
            }

            var layer = new ControlledOverride
            {
                opacity = 0f,
                type = ControlledOverrideType.Single,
                value = new ControlValue { type = ControlValueType.Null },
                isRegistryLayer = true,
                registryPriority = priority,
                registryOwner = owner
            };

            // Registry layers are the leading block of overrides; insert before the first one with a larger priority number.
            var index = 0;
            while (index < property.overrides.Count && property.overrides[index].isRegistryLayer && property.overrides[index].registryPriority <= priority) index++;
            property.overrides.Insert(index, layer);

            MarkDirty(property);
            return new ControlLayer(this, property, layer);
        }

        // An authored property on the same (target, path) is the one runtime layers go on top of.
        private ControlledProperty FindAuthored(Component target, string pathKey)
        {
            foreach (var property in properties)
            {
                if (property != null && property.target == target && property.accessor != null
                    && LayeredControlReflection.PathKey(property.accessor) == pathKey) return property;
            }
            return null;
        }

        /// Asks for the next SimulateAll to check every property of this component. Layers do not need this (they mark their own
        /// property); call it after editing the properties or their overrides by hand.
        public void MarkDirty()
        {
            _dirty = true;
            _dirtyAll = true;
        }

        /// A layer of this property changed: only that property is checked at the next SimulateAll.
        public void MarkDirty(ControlledProperty property)
        {
            _dirty = true;
            if (property.QueuedForApply) return;
            property.QueuedForApply = true;
            _dirtyProperties.Add(property);
        }

        /// Applies every active BasisLayeredControl that was marked dirty. Run by the comms update driver after the Vixxy orchestrators.
        public static void SimulateAll()
        {
            if (_tickDirty) RebuildTickArray();
            var items = _tick;
            var count = _tickCount;
            for (var i = 0; i < count; i++)
            {
                var layered = items[i];
                if (layered == null || !layered._isListed || !layered._dirty) continue;
                try { layered.ApplyAndCountWrites(layered._dirtyAll); }
                catch (Exception e)
                {
                    if (layered._applyFailureLogged) continue;
                    layered._applyFailureLogged = true;
                    BasisDebug.LogError($"[BasisLayeredControl] apply failed on {layered.name}: {e}", BasisDebug.LogTag.Avatar);
                }
            }
        }

        private static void RebuildTickArray()
        {
            var count = Active.Count;
            if (_tick.Length < count) _tick = new BasisLayeredControl[Math.Max(count, _tick.Length * 2)];
            else Array.Clear(_tick, 0, _tick.Length);
            Active.CopyTo(_tick);
            _tickCount = count;
            _tickDirty = false;
        }

        /// Re-evaluates every property whose overrides (or initialValue) changed since the last run,
        /// and writes to the component only when the resolved value differs from the one last written.
        public void Apply()
        {
            ApplyAndCountWrites();
        }

        /// Apply(), returning the number of property writes (diagnostics, tests). Checks every property; SimulateAll
        /// only checks the properties whose layers changed, unless MarkDirty() was called.
        public int ApplyAndCountWrites() => ApplyAndCountWrites(true);

        private int ApplyAndCountWrites(bool everyProperty)
        {
            _dirty = false;
            _dirtyAll = false;

            // The queue is emptied first: a property that was queued is checked now, whichever way we go through them.
            (_dirtyScratch, _dirtyProperties) = (_dirtyProperties, _dirtyScratch);
            foreach (var property in _dirtyScratch) property.QueuedForApply = false;

            var written = 0;
            // Taken out of the field while in use, in case a write leads back here.
            var swapped = _swapped ?? new List<ControlledProperty>();
            _swapped = null;
            swapped.Clear();
            if (everyProperty)
            {
                ApplyList(properties, ref written, swapped);
                ApplyList(RuntimeProperties, ref written, swapped);
            }
            else
            {
                ApplyList(_dirtyScratch, ref written, swapped);
            }
            _dirtyScratch.Clear();

            // A material slot now holds a fresh copy: every other property acting on that slot's material (e.g. materials[2].color),
            // or on every material of the renderer (a ShaderProperty), applies its current value again to the new copy.
            var swaps = swapped.Count;
            for (var i = 0; i < swaps; i++)
            {
                var swap = swapped[i];
                if (!swap.TryGetMaterialSlot(out var renderer, out var slot)) continue;
                written += ReapplyInSlot(properties, swap, renderer, slot);
                written += ReapplyInSlot(RuntimeProperties, swap, renderer, slot);
            }
            swapped.Clear();
            _swapped = swapped;
            return written;
        }

        private static void ApplyList(List<ControlledProperty> list, ref int written, List<ControlledProperty> swapped)
        {
            var count = list.Count;
            for (var i = 0; i < count; i++)
            {
                var property = list[i];
                if (property == null || !property.ApplyIfChanged()) continue;
                written++;
                if (property.ReplacedMaterialSlot) swapped.Add(property);
            }
        }

        private static int ReapplyInSlot(List<ControlledProperty> list, ControlledProperty swap, Renderer renderer, int slot)
        {
            var written = 0;
            var count = list.Count;
            for (var i = 0; i < count; i++)
            {
                var property = list[i];
                if (property == null || property == swap) continue;
                if (property.ActsInsideMaterialSlot(renderer, slot))
                {
                    if (property.Reapply()) written++;
                }
                else if (property.ActsOnEveryMaterialOf(renderer))
                {
                    if (property.ReapplyIfAnyLayerApplies()) written++;
                }
            }
            return written;
        }

        private void OnEnable()
        {
            _isListed = true;
            if (!Active.Contains(this))
            {
                Active.Add(this);
                _tickDirty = true;
            }
        }

        private void OnDisable()
        {
            Unlist();
        }

        private void Unlist()
        {
            _isListed = false;
            if (Active.Remove(this)) _tickDirty = true;
        }

        private void OnDestroy()
        {
            Unlist();
            ReleaseAll(properties);
            ReleaseAll(RuntimeProperties);
        }

        private static void ReleaseAll(List<ControlledProperty> list)
        {
            foreach (var property in list)
            {
                property?.ReleaseMaterialCopy();
                property?.ReleaseRendererInstances();
            }
        }
    }
}
