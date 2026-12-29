using System;
using UnityEngine;

namespace Basis.Scripts.LayeredControl
{
    /// OkLab interpolation (https://bottosson.github.io/posts/oklab/).
    /// Colors are taken as Unity colors (sRGB gamma); the result is converted back to gamma, so t = 0 and t = 1
    /// give back the inputs. Alpha is interpolated linearly.
    /// OkLab is not meant for HDR values (https://blog.selfshadow.com/publications/s2025-shading-course/pdi/s2025_pbs_pdi_slides.pdf,
    /// page 141); callers decide when to use it.
    public static class LayeredControlOkLab
    {
        /// Returns false if any of the RGB components is above 1.
        public static bool IsBelowHDR(Color color)
        {
            return color.r <= 1f && color.g <= 1f && color.b <= 1f;
        }

        /// A vector is only taken for a color when its XYZ are all within [0, 1].
        public static bool IsColorLike(Vector3 v)
        {
            return v.x >= 0f && v.x <= 1f && v.y >= 0f && v.y <= 1f && v.z >= 0f && v.z <= 1f;
        }

        public static Color Lerp(Color a, Color b, float t)
        {
            var labA = LinearToOkLab(a.linear);
            var labB = LinearToOkLab(b.linear);
            var lab = labA + (labB - labA) * t;
            var linear = OkLabToLinear(lab);
            var gamma = new Color(linear.x, linear.y, linear.z, 1f).gamma;
            gamma.a = a.a + (b.a - a.a) * t;
            return gamma;
        }

        public static Vector4 Lerp(Vector4 a, Vector4 b, float t)
        {
            var c = Lerp(new Color(a.x, a.y, a.z, a.w), new Color(b.x, b.y, b.z, b.w), t);
            return new Vector4(c.r, c.g, c.b, c.a);
        }

        public static Vector3 Lerp(Vector3 a, Vector3 b, float t)
        {
            var c = Lerp(new Color(a.x, a.y, a.z, 1f), new Color(b.x, b.y, b.z, 1f), t);
            return new Vector3(c.r, c.g, c.b);
        }

        public static Vector3 LinearToOkLab(Color rgb)
        {
            var r = rgb.r;
            var g = rgb.g;
            var b = rgb.b;

            var l = Cbrt(0.4122214708f * r + 0.5363325363f * g + 0.0514459929f * b);
            var m = Cbrt(0.2119034982f * r + 0.6806995451f * g + 0.1073969566f * b);
            var s = Cbrt(0.0883024619f * r + 0.2817188376f * g + 0.6299787005f * b);

            return new Vector3(
                0.2104542553f * l + 0.7936177850f * m - 0.0040720468f * s,
                1.9779984951f * l - 2.4285922050f * m + 0.4505937099f * s,
                0.0259040371f * l + 0.7827717662f * m - 0.8086757660f * s);
        }

        public static Vector3 OkLabToLinear(Vector3 lab)
        {
            var l = lab.x + 0.3963377774f * lab.y + 0.2158037573f * lab.z;
            var m = lab.x - 0.1055613458f * lab.y - 0.0638541728f * lab.z;
            var s = lab.x - 0.0894841775f * lab.y - 1.2914855480f * lab.z;

            l = l * l * l;
            m = m * m * m;
            s = s * s * s;

            return new Vector3(
                4.0767416621f * l - 3.3077115913f * m + 0.2309699292f * s,
                -1.2684380046f * l + 2.6097574011f * m - 0.3413193965f * s,
                -0.0041960863f * l - 0.7034186147f * m + 1.7076147010f * s);
        }

        // Sign-preserving cube root (Mathf.Pow returns NaN for negative inputs).
        private static float Cbrt(float x)
        {
            return (float)Math.Cbrt(x);
        }
    }
}
