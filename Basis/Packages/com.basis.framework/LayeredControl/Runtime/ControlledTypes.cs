using System;
using System.Collections.Generic;
using UnityEngine;

namespace Basis.Scripts.LayeredControl
{
    [Serializable]
    public class ControlledAccessor
    {
        public ControlledAccessorType type;
        public string name;
        public int index;
    }

    public enum ControlledAccessorType
    {
        Field,
        Property,
        Index,
        /// Last step only. name = shader property name. On a Material: sets that property (float, int, bool, Color, Vector2/3/4,
        /// Quaternion as a vector, Texture or null for a texture). On a Renderer: sets it on every material slot that has it,
        /// on the renderer's own material instances (never the shared ones). Replaces MaterialPropertyBlock.
        ShaderProperty,
        /// Last step only, on a SkinnedMeshRenderer. name = blend shape name; the value is the weight (0 to 100).
        BlendShape,
        /// Last step only, on any component. The value is a bool: Transform toggles its GameObject (SetActive);
        /// Behaviour, Renderer, Collider, Cloth and LODGroup toggle their enabled state. name is unused.
        Toggle
    }

    [Serializable]
    public class ControlledOverride
    {
        /// Between 0 and 1. 0: this override is ignored. 1: it hides everything below it.
        /// In between: interpolates from what is resolved below it towards this value.
        /// Inside a Mix list, this is the item's weight instead.
        public float opacity;
        /// Single: value is the value. Mix: items are averaged using their opacity as weight (items may themselves be Mix).
        public ControlledOverrideType type;
        /// Used when type is Single. A null value counts as the null value.
        public ControlValue value;
        /// Used when type is Mix. Serialized by reference, as Unity cannot nest the same class inside itself.
        [SerializeReference] public List<ControlledOverride> items;

        // Set for layers made through BasisLayeredControl.Register; they are kept above authored overrides, sorted by priority.
        [NonSerialized] public bool isRegistryLayer;
        [NonSerialized] public int registryPriority;
        // Who registered this layer (e.g. a Vixxy control), for the inspector; may be null.
        [NonSerialized] public UnityEngine.Object registryOwner;

        /// opacity clamped to [0, 1]; NaN counts as 0.
        public float ClampedOpacity => float.IsNaN(opacity) ? 0f : Math.Max(0f, Math.Min(1f, opacity));
    }

    /// A layer registered through BasisLayeredControl.Register. The registering control owns it:
    /// Set its value and opacity as often as needed, and Release it when done (the property then falls back to the layer below).
    public sealed class ControlLayer
    {
        private readonly BasisLayeredControl _owner;
        private readonly ControlledProperty _property;
        private ControlledOverride _layer;

        public ControlLayer(BasisLayeredControl owner, ControlledProperty property, ControlledOverride layer)
        {
            _owner = owner;
            _property = property;
            _layer = layer;
        }

        public bool IsReleased => _layer == null;
        /// The base value of the property this layer is over: what it holds when no layer applies (captured when it was first registered).
        public object InitialValue => _property?.initialValue?.Get();
        /// Lower number = higher priority. Equal priorities: the layer registered first wins.
        public int Priority => _layer != null ? _layer.registryPriority : 0;

        /// Sets the value (any type ControlValue supports) and the opacity (0: ignored, 1: hides everything below).
        public void Set(object value, float opacity) => SetValue(LayeredValue.From(value), opacity);

        /// Set, without boxing the value.
        public void SetValue(in LayeredValue value, float opacity)
        {
            if (_layer == null) return;
            if (_layer.opacity == opacity && _layer.value.Matches(value)) return;
            _layer.value.Store(value);
            _layer.opacity = opacity;
            _owner.MarkDirty(_property);
        }

        public void SetOpacity(float opacity)
        {
            if (_layer == null || _layer.opacity == opacity) return;
            _layer.opacity = opacity;
            _owner.MarkDirty(_property);
        }

        /// Removes the layer. Does nothing if it was already released.
        public void Release()
        {
            if (_layer == null) return;
            _property.overrides.Remove(_layer);
            _layer = null;
            _owner.MarkDirty(_property);
        }
    }

    public enum ControlledOverrideType
    {
        Single,
        Mix
    }

    public enum ControlValueType
    {
        Float,
        Double,
        Int,
        Bool,
        String,
        Vector2,
        Vector3,
        Vector4,
        Color,
        Quaternion,
        /// A reference to a UnityEngine.Object (material, mesh, texture, component, ...).
        Object,
        /// The null value (e.g. clears a reference).
        Null
    }

    /// A value Unity can serialize: a type selector and one field per supported type; only the selected one is used.
    /// Implicit conversions from the supported types keep code short: <c>property.initialValue = Color.red;</c>.
    [Serializable]
    public class ControlValue
    {
        public ControlValueType type;
        public float floatValue;
        public double doubleValue;
        public int intValue;
        public bool boolValue;
        public string stringValue;
        public Vector2 vector2Value;
        public Vector3 vector3Value;
        public Vector4 vector4Value;
        public Color colorValue;
        public Quaternion quaternionValue = Quaternion.identity;
        public UnityEngine.Object objectValue;

        /// The selected value, boxed (null for Null, or an empty reference).
        public object Get()
        {
            switch (type)
            {
                case ControlValueType.Float: return floatValue;
                case ControlValueType.Double: return doubleValue;
                case ControlValueType.Int: return intValue;
                case ControlValueType.Bool: return boolValue;
                case ControlValueType.String: return stringValue;
                case ControlValueType.Vector2: return vector2Value;
                case ControlValueType.Vector3: return vector3Value;
                case ControlValueType.Vector4: return vector4Value;
                case ControlValueType.Color: return colorValue;
                case ControlValueType.Quaternion: return quaternionValue;
                case ControlValueType.Object: return objectValue != null ? objectValue : null;
                default: return null;
            }
        }

        /// True if Get() would be equal to other, without boxing this value (same type and same value: a float is not equal to an int).
        public bool EqualsBoxed(object other)
        {
            switch (type)
            {
                case ControlValueType.Float: return other is float f && floatValue.Equals(f);
                case ControlValueType.Double: return other is double d && doubleValue.Equals(d);
                case ControlValueType.Int: return other is int i && intValue == i;
                case ControlValueType.Bool: return other is bool b && boolValue == b;
                case ControlValueType.String: return other is string s ? string.Equals(stringValue, s) : (other == null && stringValue == null);
                case ControlValueType.Vector2: return other is Vector2 v2 && vector2Value.Equals(v2);
                case ControlValueType.Vector3: return other is Vector3 v3 && vector3Value.Equals(v3);
                case ControlValueType.Vector4: return other is Vector4 v4 && vector4Value.Equals(v4);
                case ControlValueType.Color: return other is Color c && colorValue.Equals(c);
                case ControlValueType.Quaternion: return other is Quaternion q && quaternionValue.Equals(q);
                case ControlValueType.Object: return Equals(objectValue != null ? objectValue : null, other);
                default: return other == null;
            }
        }

        /// The selected value, without boxing it.
        public LayeredValue ToLayered()
        {
            switch (type)
            {
                case ControlValueType.Float: return LayeredValue.Of(floatValue);
                case ControlValueType.Double: return LayeredValue.Of(doubleValue);
                case ControlValueType.Int: return LayeredValue.Of(intValue);
                case ControlValueType.Bool: return LayeredValue.Of(boolValue);
                case ControlValueType.String: return LayeredValue.Of(stringValue);
                case ControlValueType.Vector2: return LayeredValue.Of(vector2Value);
                case ControlValueType.Vector3: return LayeredValue.Of(vector3Value);
                case ControlValueType.Vector4: return LayeredValue.Of(vector4Value);
                case ControlValueType.Color: return LayeredValue.Of(colorValue);
                case ControlValueType.Quaternion: return LayeredValue.Of(quaternionValue);
                case ControlValueType.Object: return LayeredValue.Of(objectValue);
                default: return LayeredValue.Null;
            }
        }

        /// True if this holds the same type and value as other.
        public bool Matches(in LayeredValue other)
        {
            // Most layers are floats: they are compared without making a LayeredValue.
            if (type == ControlValueType.Float) return other.Type == ControlValueType.Float && other.Number.Equals((double)floatValue);
            return ToLayered().Equals(other);
        }

        /// Sets this ControlValue to a LayeredValue, in place.
        public void Store(in LayeredValue value)
        {
            type = value.Type;
            switch (type)
            {
                case ControlValueType.Float: floatValue = (float)value.Number; break;
                case ControlValueType.Double: doubleValue = value.Number; break;
                case ControlValueType.Int: intValue = (int)value.Number; break;
                case ControlValueType.Bool: boolValue = value.Bool; break;
                case ControlValueType.String: stringValue = (string)value.Reference; break;
                case ControlValueType.Vector2: vector2Value = value.Vector2; break;
                case ControlValueType.Vector3: vector3Value = value.Vector3; break;
                case ControlValueType.Vector4: vector4Value = value.Vector4; break;
                case ControlValueType.Color: colorValue = value.Color; break;
                case ControlValueType.Quaternion: quaternionValue = value.Quaternion; break;
                case ControlValueType.Object: objectValue = (UnityEngine.Object)value.Reference; break;
            }
        }

        /// Builds a ControlValue from a boxed supported value (float, double, int, bool, string, Vector2/3/4, Color, Quaternion,
        /// UnityEngine.Object, enum as its int); null gives the Null type.
        public static ControlValue From(object value)
        {
            var result = new ControlValue();
            result.Assign(value);
            return result;
        }

        /// Sets this ControlValue to a boxed supported value, in place (see From).
        public void Assign(object value)
        {
            switch (value)
            {
                case null: type = ControlValueType.Null; break;
                case float f: type = ControlValueType.Float; floatValue = f; break;
                case double d: type = ControlValueType.Double; doubleValue = d; break;
                case int i: type = ControlValueType.Int; intValue = i; break;
                case Enum e: type = ControlValueType.Int; intValue = Convert.ToInt32(e); break;
                case bool b: type = ControlValueType.Bool; boolValue = b; break;
                case string s: type = ControlValueType.String; stringValue = s; break;
                case Vector2 v2: type = ControlValueType.Vector2; vector2Value = v2; break;
                case Vector3 v3: type = ControlValueType.Vector3; vector3Value = v3; break;
                case Vector4 v4: type = ControlValueType.Vector4; vector4Value = v4; break;
                case Color c: type = ControlValueType.Color; colorValue = c; break;
                case Quaternion q: type = ControlValueType.Quaternion; quaternionValue = q; break;
                case UnityEngine.Object o: type = ControlValueType.Object; objectValue = o; break;
                default: throw new ArgumentException($"Unsupported ControlValue type {value.GetType().Name}");
            }
        }

        public static implicit operator ControlValue(float v) => new ControlValue { type = ControlValueType.Float, floatValue = v };
        public static implicit operator ControlValue(double v) => new ControlValue { type = ControlValueType.Double, doubleValue = v };
        public static implicit operator ControlValue(int v) => new ControlValue { type = ControlValueType.Int, intValue = v };
        public static implicit operator ControlValue(bool v) => new ControlValue { type = ControlValueType.Bool, boolValue = v };
        public static implicit operator ControlValue(string v) => new ControlValue { type = ControlValueType.String, stringValue = v };
        public static implicit operator ControlValue(Vector2 v) => new ControlValue { type = ControlValueType.Vector2, vector2Value = v };
        public static implicit operator ControlValue(Vector3 v) => new ControlValue { type = ControlValueType.Vector3, vector3Value = v };
        public static implicit operator ControlValue(Vector4 v) => new ControlValue { type = ControlValueType.Vector4, vector4Value = v };
        public static implicit operator ControlValue(Color v) => new ControlValue { type = ControlValueType.Color, colorValue = v };
        public static implicit operator ControlValue(Quaternion v) => new ControlValue { type = ControlValueType.Quaternion, quaternionValue = v };
        public static implicit operator ControlValue(UnityEngine.Object v) => new ControlValue { type = ControlValueType.Object, objectValue = v };
    }

    /// How a ControlledProperty interpolates. A mode that does not apply to a type behaves as Recommended.
    /// Numbers are always interpolated linearly; values that cannot be interpolated switch at 0.5 (layers)
    /// or go to the heaviest item (Mix).
    public enum ControlledInterpolation
    {
        /// Color, Vector3, Vector4: OkLab, unless a side is HDR (color: RGB above 1; vector: XYZ outside [0, 1]),
        /// then Unity. Quaternion: Spherical. Vector2: Unity.
        Recommended,
        /// Color, Vector3, Vector4 (XYZ = RGB, W = alpha): OkLab, even for HDR values.
        OkLab,
        /// Unity's linear interpolation (Color/Vector LerpUnclamped, Quaternion.LerpUnclamped).
        Unity,
        /// Vector2, Vector3: Slerp. Vector4: Slerp on XYZ, Lerp on W. Quaternion: Slerp.
        Spherical,
        /// Quaternion: each Euler angle interpolated on its own axis (shortest way). Vector3: per-axis Lerp (angles).
        Euler
    }

    /// Snapshot of one ControlledOverride. For a Mix, children mirror the nested list
    /// and effective caches its weighted average until something relevant inside changes.
    public sealed class OverrideNode
    {
        public float weight = float.NaN; // clamped opacity (layer) or weight (inside a Mix); NaN = never synced
        public ControlledOverrideType type;
        public LayeredValue value;               // Single: the value
        public IList<ControlledOverride> items;  // Mix: the list
        public OverrideNode[] children;
        public bool dirty = true;
        public LayeredValue effective;           // Mix: the cached average
        public bool hasEffective;                // Mix: false if the list gives nothing (the layer then lets the value below through)

        public const int MaxMixDepth = 32;

        /// Copies o into node without computing anything. Returns true if node's value may have changed;
        /// weightChanged tells whether its (clamped) opacity changed. A Mix becomes dirty only when a change
        /// inside it can affect its weighted average; it is recomputed later, and only if it is used.
        public bool Sync(ControlledOverride o, int depth, out bool weightChanged)
        {
            if (depth > MaxMixDepth) throw new InvalidOperationException($"Mix nested deeper than {MaxMixDepth} (does a Mix contain itself?)");

            var newWeight = o != null ? o.ClampedOpacity : 0f;
            weightChanged = newWeight != weight;
            weight = newWeight;

            var newType = o != null ? o.type : ControlledOverrideType.Single;
            var valueChanged = false;
            if (newType != type)
            {
                type = newType;
                children = null;
                valueChanged = true;
            }

            if (newType == ControlledOverrideType.Single)
            {
                if (o?.value == null)
                {
                    if (!value.IsNull) valueChanged = true;
                    value = LayeredValue.Null;
                }
                else if (!o.value.Matches(value))
                {
                    valueChanged = true;
                    value = o.value.ToLayered();
                }
                items = null;
                dirty = false;
                return valueChanged;
            }

            var newItems = (IList<ControlledOverride>)o.items;
            if (!ReferenceEquals(newItems, items)) valueChanged = true;
            items = newItems;

            var count = items != null ? items.Count : 0;
            if (children == null || children.Length != count)
            {
                children = new OverrideNode[count];
                for (var j = 0; j < count; j++) children[j] = new OverrideNode();
                valueChanged = true;
            }
            for (var j = 0; j < count; j++)
            {
                var child = children[j];
                var childValueChanged = child.Sync(items[j], depth + 1, out var childWeightChanged);
                // A new value on an item of weight 0 has no impact, unless it is the first item
                // (the first item wins when all weights are 0).
                if (childWeightChanged || (childValueChanged && (child.weight > 0f || j == 0))) valueChanged = true;
            }
            if (valueChanged) dirty = true;
            return valueChanged;
        }
    }
}
