using System;
using UnityEngine;

namespace Basis.Scripts.LayeredControl
{
    /// Interpolation between values, per ControlledInterpolation mode.
    public static class LayeredControlInterpolation
    {
        /// Interpolates from below (t = 0) to above (t = 1).
        /// Values that cannot be interpolated switch from below to above at t = 0.5.
        public static LayeredValue Interpolate(in LayeredValue below, in LayeredValue above, float t, ControlledInterpolation mode)
        {
            if (below.IsNull || above.IsNull) return t >= 0.5f ? above : below;

            if (below.IsNumber && above.IsNumber)
            {
                var mixed = below.Number + (above.Number - below.Number) * t;
                switch (above.Type)
                {
                    case ControlValueType.Float: return LayeredValue.Of((float)mixed);
                    case ControlValueType.Double: return LayeredValue.Of(mixed);
                    default: return LayeredValue.Of(Convert.ToInt32(Math.Round(mixed, MidpointRounding.AwayFromZero)));
                }
            }

            if (TryLerp(below, above, t, mode, out var result)) return result;
            return t >= 0.5f ? above : below;
        }

        /// Interpolate on boxed values (tests).
        public static object Interpolate(object below, object above, float t, ControlledInterpolation mode)
        {
            return Interpolate(LayeredValue.From(below), LayeredValue.From(above), t, mode).Boxed();
        }

        /// Interpolates the Unity value types (same type on both sides) using mode; numbers are handled by the callers.
        /// A mode that does not apply to a type behaves as Recommended for that type.
        public static bool TryLerp(in LayeredValue a, in LayeredValue b, float t, ControlledInterpolation mode, out LayeredValue result)
        {
            result = default;
            if (a.Type != b.Type) return false;
            switch (b.Type)
            {
                case ControlValueType.Color:
                    result = LayeredValue.Of(LerpColor(a.Color, b.Color, t, mode));
                    return true;
                case ControlValueType.Vector4:
                    result = LayeredValue.Of(LerpVector4(a.Vector4, b.Vector4, t, mode));
                    return true;
                case ControlValueType.Vector3:
                    result = LayeredValue.Of(LerpVector3(a.Vector3, b.Vector3, t, mode));
                    return true;
                case ControlValueType.Vector2:
                    result = LayeredValue.Of(mode == ControlledInterpolation.Spherical
                        ? (Vector2)Vector3.SlerpUnclamped(a.Vector2, b.Vector2, t)
                        : Vector2.LerpUnclamped(a.Vector2, b.Vector2, t));
                    return true;
                case ControlValueType.Quaternion:
                    result = LayeredValue.Of(LerpQuaternion(a.Quaternion, b.Quaternion, t, mode));
                    return true;
                default:
                    return false;
            }
        }

        private static Color LerpColor(Color a, Color b, float t, ControlledInterpolation mode)
        {
            switch (mode)
            {
                case ControlledInterpolation.OkLab:
                    return LayeredControlOkLab.Lerp(a, b, t);
                case ControlledInterpolation.Unity:
                    return Color.LerpUnclamped(a, b, t);
                default: // Recommended (Spherical and Euler do not apply to colors)
                    // OkLab is not meant for HDR: fall back to Unity's interpolation when either side is HDR.
                    return LayeredControlOkLab.IsBelowHDR(a) && LayeredControlOkLab.IsBelowHDR(b)
                        ? LayeredControlOkLab.Lerp(a, b, t)
                        : Color.LerpUnclamped(a, b, t);
            }
        }

        private static Vector4 LerpVector4(Vector4 a, Vector4 b, float t, ControlledInterpolation mode)
        {
            switch (mode)
            {
                case ControlledInterpolation.OkLab:
                    return LayeredControlOkLab.Lerp(a, b, t);
                case ControlledInterpolation.Unity:
                    return Vector4.LerpUnclamped(a, b, t);
                case ControlledInterpolation.Spherical:
                {
                    // Like Vixxy's VectorXYZSpherical: slerp for XYZ, lerp for W.
                    var xyz = Vector3.SlerpUnclamped(a, b, t);
                    return new Vector4(xyz.x, xyz.y, xyz.z, a.w + (b.w - a.w) * t);
                }
                default: // Recommended (Euler does not apply)
                    // A vector is treated as a color (XYZ = RGB, W = alpha) only when it is not HDR.
                    return LayeredControlOkLab.IsColorLike(a) && LayeredControlOkLab.IsColorLike(b)
                        ? LayeredControlOkLab.Lerp(a, b, t)
                        : Vector4.LerpUnclamped(a, b, t);
            }
        }

        private static Vector3 LerpVector3(Vector3 a, Vector3 b, float t, ControlledInterpolation mode)
        {
            switch (mode)
            {
                case ControlledInterpolation.OkLab:
                    return LayeredControlOkLab.Lerp(a, b, t);
                case ControlledInterpolation.Unity:
                case ControlledInterpolation.Euler: // Euler angles: each axis interpolated on its own, like Vixxy
                    return Vector3.LerpUnclamped(a, b, t);
                case ControlledInterpolation.Spherical:
                    return Vector3.SlerpUnclamped(a, b, t);
                default: // Recommended
                    return LayeredControlOkLab.IsColorLike(a) && LayeredControlOkLab.IsColorLike(b)
                        ? LayeredControlOkLab.Lerp(a, b, t)
                        : Vector3.LerpUnclamped(a, b, t);
            }
        }

        private static Quaternion LerpQuaternion(Quaternion a, Quaternion b, float t, ControlledInterpolation mode)
        {
            switch (mode)
            {
                case ControlledInterpolation.Unity:
                    return Quaternion.LerpUnclamped(a, b, t);
                case ControlledInterpolation.Euler:
                {
                    // Each Euler angle takes the shortest way on its own axis.
                    var ea = a.eulerAngles;
                    var eb = b.eulerAngles;
                    return Quaternion.Euler(
                        Mathf.LerpAngle(ea.x, eb.x, t),
                        Mathf.LerpAngle(ea.y, eb.y, t),
                        Mathf.LerpAngle(ea.z, eb.z, t));
                }
                default: // Recommended, Spherical (OkLab does not apply)
                    return Quaternion.SlerpUnclamped(a, b, t);
            }
        }
    }
}
