using System;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Basis.Scripts.LayeredControl
{
    /// A value on its way through the layers: any type a ControlValue supports, held without boxing.
    /// default is the null value. A null string or a missing object reference is the null value too.
    public readonly struct LayeredValue : IEquatable<LayeredValue>
    {
        private readonly bool _isSet;
        private readonly ControlValueType _type;
        public readonly Vector4 Vector4;   // Vector2/3/4, Color, Quaternion
        public readonly double Number;    // Float, Double, Int, Bool
        public readonly object Reference; // String, Object

        private LayeredValue(ControlValueType type, double number) { _isSet = true; _type = type; Vector4 = default; Number = number; Reference = null; }
        private LayeredValue(ControlValueType type, Vector4 vector) { _isSet = true; _type = type; Vector4 = vector; Number = 0; Reference = null; }
        private LayeredValue(ControlValueType type, object reference) { _isSet = true; _type = type; Vector4 = default; Number = 0; Reference = reference; }

        public static LayeredValue Null => default;

        public ControlValueType Type => _isSet ? _type : ControlValueType.Null;
        public bool IsNull => !_isSet;
        /// Float, Double or Int (not Bool).
        public bool IsNumber => _isSet && (_type == ControlValueType.Float || _type == ControlValueType.Double || _type == ControlValueType.Int);

        // Each of these, and the fields above, is only meaningful for the matching Type (Number also for Bool: 0 or 1).
        public bool Bool => Number != 0;
        public Vector2 Vector2 => new Vector2(Vector4.x, Vector4.y);
        public Vector3 Vector3 => new Vector3(Vector4.x, Vector4.y, Vector4.z);
        public Color Color => new Color(Vector4.x, Vector4.y, Vector4.z, Vector4.w);
        public Quaternion Quaternion => new Quaternion(Vector4.x, Vector4.y, Vector4.z, Vector4.w);

        public static LayeredValue Of(float v) => new LayeredValue(ControlValueType.Float, (double)v);
        public static LayeredValue Of(double v) => new LayeredValue(ControlValueType.Double, v);
        public static LayeredValue Of(int v) => new LayeredValue(ControlValueType.Int, (double)v);
        public static LayeredValue Of(bool v) => new LayeredValue(ControlValueType.Bool, v ? 1d : 0d);
        public static LayeredValue Of(string v) => v == null ? default : new LayeredValue(ControlValueType.String, (object)v);
        public static LayeredValue Of(Vector2 v) => new LayeredValue(ControlValueType.Vector2, new Vector4(v.x, v.y, 0f, 0f));
        public static LayeredValue Of(Vector3 v) => new LayeredValue(ControlValueType.Vector3, new Vector4(v.x, v.y, v.z, 0f));
        public static LayeredValue Of(Vector4 v) => new LayeredValue(ControlValueType.Vector4, v);
        public static LayeredValue Of(Color v) => new LayeredValue(ControlValueType.Color, new Vector4(v.r, v.g, v.b, v.a));
        public static LayeredValue Of(Quaternion v) => new LayeredValue(ControlValueType.Quaternion, new Vector4(v.x, v.y, v.z, v.w));
        public static LayeredValue Of(UnityEngine.Object v) => v == null ? default : new LayeredValue(ControlValueType.Object, (object)v);

        /// From a boxed supported value (see ControlValue.From).
        public static LayeredValue From(object value)
        {
            switch (value)
            {
                case null: return default;
                case float f: return Of(f);
                case double d: return Of(d);
                case int i: return Of(i);
                case Enum e: return Of(Convert.ToInt32(e));
                case bool b: return Of(b);
                case string s: return Of(s);
                case Vector2 v2: return Of(v2);
                case Vector3 v3: return Of(v3);
                case Vector4 v4: return Of(v4);
                case Color c: return Of(c);
                case Quaternion q: return Of(q);
                case UnityEngine.Object o: return Of(o);
                default: throw new ArgumentException($"Unsupported ControlValue type {value.GetType().Name}");
            }
        }

        /// From(object) for a statically known type, without boxing the supported value types.
        public static LayeredValue From<T>(T value)
        {
            LayeredValueConverters.Ensure();
            var make = LayeredValueOf<T>.Make;
            return make != null ? make(value) : From((object)value);
        }

        /// The value as an object (boxes value types); null for the null value.
        public object Boxed()
        {
            switch (Type)
            {
                case ControlValueType.Float: return (float)Number;
                case ControlValueType.Double: return Number;
                case ControlValueType.Int: return (int)Number;
                case ControlValueType.Bool: return Bool;
                case ControlValueType.Vector2: return Vector2;
                case ControlValueType.Vector3: return Vector3;
                case ControlValueType.Vector4: return Vector4;
                case ControlValueType.Color: return Color;
                case ControlValueType.Quaternion: return Quaternion;
                case ControlValueType.String:
                case ControlValueType.Object: return Reference;
                default: return null;
            }
        }

        /// Same type and same value: a float is not equal to an int.
        public bool Equals(LayeredValue other)
        {
            if (Type != other.Type) return false;
            switch (Type)
            {
                case ControlValueType.Float:
                case ControlValueType.Double:
                case ControlValueType.Int:
                case ControlValueType.Bool: return Number.Equals(other.Number);
                case ControlValueType.Vector2:
                case ControlValueType.Vector3:
                case ControlValueType.Vector4:
                case ControlValueType.Color:
                case ControlValueType.Quaternion:
                    return Vector4.x.Equals(other.Vector4.x) && Vector4.y.Equals(other.Vector4.y)
                        && Vector4.z.Equals(other.Vector4.z) && Vector4.w.Equals(other.Vector4.w);
                case ControlValueType.String:
                case ControlValueType.Object: return object.Equals(Reference, other.Reference);
                default: return true;
            }
        }

        public override bool Equals(object obj) => obj is LayeredValue other && Equals(other);
        public override int GetHashCode() => ((int)Type * 397) ^ Number.GetHashCode() ^ Vector4.GetHashCode() ^ (Reference?.GetHashCode() ?? 0);
        public override string ToString() => Boxed()?.ToString() ?? "null";
    }

    /// Reads a LayeredValue as T without boxing; false when it needs a conversion (the caller then coerces the boxed value).
    public delegate bool LayeredValueReader<T>(in LayeredValue value, out T result);

    // The delegates are stateless and depend only on the type: nothing to reset between play sessions.
    [NoAutoStaticsCleanup]
    public static class LayeredValueAs<T>
    {
        public static LayeredValueReader<T> Read = typeof(T).IsValueType ? null : (LayeredValueReader<T>)ReadReference;

        private static bool ReadReference(in LayeredValue value, out T result)
        {
            if (value.IsNull) { result = default; return true; }
            if (value.Reference is T typed) { result = typed; return true; }
            result = default;
            return false;
        }
    }

    [NoAutoStaticsCleanup]
    public static class LayeredValueOf<T>
    {
        public static Func<T, LayeredValue> Make;
    }

    /// Registers the readers and makers of the value types a ControlValue supports.
    [NoAutoStaticsCleanup]
    public static class LayeredValueConverters
    {
        static LayeredValueConverters()
        {
            LayeredValueOf<float>.Make = LayeredValue.Of;
            LayeredValueOf<double>.Make = LayeredValue.Of;
            LayeredValueOf<int>.Make = LayeredValue.Of;
            LayeredValueOf<bool>.Make = LayeredValue.Of;
            LayeredValueOf<Vector2>.Make = LayeredValue.Of;
            LayeredValueOf<Vector3>.Make = LayeredValue.Of;
            LayeredValueOf<Vector4>.Make = LayeredValue.Of;
            LayeredValueOf<Color>.Make = LayeredValue.Of;
            LayeredValueOf<Quaternion>.Make = LayeredValue.Of;

            LayeredValueAs<float>.Read = (in LayeredValue v, out float r) => { r = (float)v.Number; return v.IsNumber; };
            LayeredValueAs<double>.Read = (in LayeredValue v, out double r) => { r = v.Number; return v.IsNumber; };
            LayeredValueAs<int>.Read = (in LayeredValue v, out int r) => { r = (int)v.Number; return v.Type == ControlValueType.Int; };
            LayeredValueAs<bool>.Read = (in LayeredValue v, out bool r) => { r = v.Bool; return v.Type == ControlValueType.Bool; };
            LayeredValueAs<Vector2>.Read = (in LayeredValue v, out Vector2 r) => { r = v.Vector2; return v.Type == ControlValueType.Vector2; };
            LayeredValueAs<Vector3>.Read = (in LayeredValue v, out Vector3 r) => { r = v.Vector3; return v.Type == ControlValueType.Vector3; };
            LayeredValueAs<Vector4>.Read = (in LayeredValue v, out Vector4 r) => { r = v.Vector4; return v.Type == ControlValueType.Vector4; };
            LayeredValueAs<Color>.Read = (in LayeredValue v, out Color r) => { r = v.Color; return v.Type == ControlValueType.Color; };
            LayeredValueAs<Quaternion>.Read = (in LayeredValue v, out Quaternion r) => { r = v.Quaternion; return v.Type == ControlValueType.Quaternion; };
        }

        /// Makes sure the static constructor ran.
        public static void Ensure() { }
    }
}
