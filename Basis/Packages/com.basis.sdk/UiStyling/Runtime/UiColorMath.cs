using UnityEngine;

namespace Basis.BasisUI.Styling
{
    /// <summary>Reading, writing and comparing colours the player chooses. Nothing here needs a scene.</summary>
    public static class UiColorMath
    {
        /// <summary>What small text needs to be read without effort, and what is still found at a glance.</summary>
        public const float EasyContrast = 4.5f, PoorContrast = 3f;

        /// <summary>Takes 3, 4, 6 or 8 digits, with or without a # in front.</summary>
        public static bool TryParse(string text, out Color color)
        {
            color = default;
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }
            int start = 0, end = text.Length;
            while (start < end && char.IsWhiteSpace(text[start]))
            {
                start++;
            }
            while (end > start && char.IsWhiteSpace(text[end - 1]))
            {
                end--;
            }
            if (start < end && text[start] == '#')
            {
                start++;
            }
            int digits = end - start;
            if (digits != 3 && digits != 4 && digits != 6 && digits != 8)
            {
                return false;
            }
            bool shortForm = digits < 6;
            int channels = shortForm ? digits : digits / 2;
            color.a = 1f;
            for (int Index = 0; Index < channels; Index++)
            {
                int high = Digit(text[start + (shortForm ? Index : Index * 2)]);
                int low = shortForm ? high : Digit(text[start + Index * 2 + 1]);
                if (high < 0 || low < 0)
                {
                    color = default;
                    return false;
                }
                color[Index] = (high * 16 + low) / 255f;
            }
            return true;
        }

        private static int Digit(char c)
        {
            if (c >= '0' && c <= '9')
            {
                return c - '0';
            }
            if (c >= 'a' && c <= 'f')
            {
                return c - 'a' + 10;
            }
            return c >= 'A' && c <= 'F' ? c - 'A' + 10 : -1;
        }

        /// <summary>Eight digits, the form every saved colour has.</summary>
        public static string Write(Color color) => Byte(color.r).ToString("X2") + Byte(color.g).ToString("X2") + Byte(color.b).ToString("X2") + Byte(color.a).ToString("X2");

        /// <summary>Six digits, or eight when it can be seen through.</summary>
        public static string Show(Color color)
        {
            string text = Write(color);
            return Byte(color.a) == 255 ? text.Substring(0, 6) : text;
        }

        private static int Byte(float value) => Mathf.RoundToInt(Mathf.Clamp01(value) * 255f);

        public static bool Same(Color a, Color b) => Byte(a.r) == Byte(b.r) && Byte(a.g) == Byte(b.g) && Byte(a.b) == Byte(b.b) && Byte(a.a) == Byte(b.a);

        public static float Luminance(Color color) => 0.2126f * Linear(color.r) + 0.7152f * Linear(color.g) + 0.0722f * Linear(color.b);

        private static float Linear(float value) => value <= 0.04045f ? value / 12.92f : Mathf.Pow((value + 0.055f) / 1.055f, 2.4f);

        /// <summary>1 for two colours that are equally bright, 21 for black on white.</summary>
        public static float Contrast(Color a, Color b)
        {
            float one = Luminance(a), other = Luminance(b);
            return (Mathf.Max(one, other) + 0.05f) / (Mathf.Min(one, other) + 0.05f);
        }

        /// <summary>What is seen where a colour lies over another.</summary>
        public static Color Over(Color top, Color under)
        {
            Color seen = Color.Lerp(under, top, top.a);
            seen.a = 1f;
            return seen;
        }

        /// <summary>The closest colour to this one that has the wanted contrast to another, its opacity kept.</summary>
        public static Color Readable(Color color, Color against, float wanted)
        {
            if (Contrast(color, against) >= wanted)
            {
                return color;
            }
            Color light = Toward(color, Color.white, against, wanted, out float lightSteps);
            Color dark = Toward(color, Color.black, against, wanted, out float darkSteps);
            Color result = lightSteps <= darkSteps ? light : dark;
            result.a = color.a;
            return result;
        }

        private static Color Toward(Color color, Color goal, Color against, float wanted, out float distance)
        {
            if (Contrast(goal, against) < wanted)
            {
                // Neither end may be far enough away, then the better of the two wins.
                distance = 2f + 1f / Contrast(goal, against);
                return goal;
            }
            float near = 0f, far = 1f;
            for (int Index = 0; Index < 16; Index++)
            {
                float middle = (near + far) * 0.5f;
                Color tried = Color.Lerp(color, goal, middle);
                // The way there may lead through the other colour's own brightness, only what lies behind it counts.
                bool behind = Luminance(goal) > Luminance(against) == Luminance(tried) > Luminance(against);
                if (behind && Contrast(tried, against) >= wanted)
                {
                    far = middle;
                }
                else
                {
                    near = middle;
                }
            }
            distance = far;
            return Color.Lerp(color, goal, far);
        }
    }

    /// <summary>A colour as the picker holds it. Grey has no hue and black no saturation, so both are remembered while it is one.</summary>
    public struct UiHsvColor
    {
        public float Hue, Saturation, Value, Alpha;

        public UiHsvColor(Color color)
        {
            Color.RGBToHSV(color, out Hue, out Saturation, out Value);
            Alpha = Mathf.Clamp01(color.a);
        }

        public Color Color
        {
            get
            {
                Color color = Color.HSVToRGB(Mathf.Clamp01(Hue), Mathf.Clamp01(Saturation), Mathf.Clamp01(Value));
                color.a = Mathf.Clamp01(Alpha);
                return color;
            }
        }

        public void Set(Color color)
        {
            if (UiColorMath.Same(Color, color))
            {
                return;
            }
            UiHsvColor next = new UiHsvColor(color);
            if (next.Value <= 0f)
            {
                next.Saturation = Saturation;
            }
            if (next.Value <= 0f || next.Saturation <= 0f)
            {
                next.Hue = Hue;
            }
            this = next;
        }
    }
}
