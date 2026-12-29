using System;
using UnityEngine;

public enum BasisReadoutStyle
{
    Plain,
    Rainbow,
    TrafficLight,
    Pulse,
    Wave,
    Sparkle,
    RetroGreen,
    RetroAmber,
}

/// <summary>The colours and the movement of the line beside the settings title. Nothing is allocated after it is made.</summary>
public sealed class BasisHeaderPaint
{
    /// <summary>
    /// The least light a colour gives, 0 to 1 linear. Measured against the brightest place the sheen makes behind the line, with
    /// the picture's tone mapping: 0.6 keeps every hue above a contrast of 4.5 to 1.
    /// </summary>
    public const float LeastLight = 0.6f;

    private const int Shades = 64, ShadesPerLetter = 2;
    private const float RainbowSaturation = 0.65f, RainbowSeconds = 8f;
    private const float PulseLow = 0.82f;
    private const float WaveHeight = 2.5f, WaveSeconds = 2.4f, WaveLetters = 12f;
    private const float SparkleSeconds = 6f, SparkleLength = 0.18f, SparkleRest = 0.86f;

    private static readonly Color Gold = new Color(1f, 0.84f, 0.36f), Green = new Color(0.36f, 1f, 0.48f), Amber = new Color(1f, 0.72f, 0.2f);

    private readonly Color32[] _shades = new Color32[Shades];
    private Color _letter;

    public BasisReadoutStyle Style { get; private set; }

    /// <summary>The colours differ from letter to letter or change with time, so the letters are painted one by one.</summary>
    public bool Paints => Style != BasisReadoutStyle.Plain && !IsRetro;
    public bool Moves => Paints && Style != BasisReadoutStyle.TrafficLight;
    public bool Lifts => Style == BasisReadoutStyle.Wave;
    private bool IsRetro => Style == BasisReadoutStyle.RetroGreen || Style == BasisReadoutStyle.RetroAmber;

    public static bool HasSpeed(BasisReadoutStyle style) => style == BasisReadoutStyle.Rainbow || style == BasisReadoutStyle.Wave || style == BasisReadoutStyle.Sparkle;

    /// <summary>The colour of the whole text, before single letters are painted.</summary>
    public Color Letter => Style == BasisReadoutStyle.RetroGreen ? Readable(Green) : Style == BasisReadoutStyle.RetroAmber ? Readable(Amber) : _letter;

    public void Set(BasisReadoutStyle style, Color letter)
    {
        Style = style;
        _letter = letter;
        if (style == BasisReadoutStyle.Rainbow)
        {
            for (int Index = 0; Index < Shades; Index++)
            {
                _shades[Index] = Readable(Color.HSVToRGB(Index / (float)Shades, RainbowSaturation, 1f));
            }
        }
        else if (style == BasisReadoutStyle.Sparkle)
        {
            Color rest = letter * SparkleRest;
            rest.a = letter.a;
            Fill(rest, Color.Lerp(rest, Gold, 0.5f), Gold);
        }
        else if (style == BasisReadoutStyle.Pulse)
        {
            Color low = letter * PulseLow;
            low.a = letter.a;
            Fill(low, Color.Lerp(low, letter, 0.5f), letter);
        }
    }

    private void Fill(Color first, Color middle, Color last)
    {
        for (int Index = 0; Index < Shades; Index++)
        {
            float place = Index * 2f / (Shades - 1);
            _shades[Index] = place < 1f ? Color.Lerp(first, middle, place) : Color.Lerp(middle, last, place - 1f);
        }
    }

    /// <param name="seconds">How long the style has been moving, at its speed.</param>
    /// <param name="second">How far the clock is into its second, 0 to 1.</param>
    public Color32 ColorOf(int letter, float seconds, float second)
    {
        switch (Style)
        {
            case BasisReadoutStyle.Rainbow:
                return _shades[((letter * ShadesPerLetter - (int)(seconds * (Shades / RainbowSeconds))) % Shades + Shades) % Shades];
            case BasisReadoutStyle.Pulse:
                return _shades[Shade(0.5f + 0.5f * Mathf.Cos(second * Mathf.PI * 2f))];
            case BasisReadoutStyle.Sparkle:
                // The golden ratio spreads the letters over the time without two neighbours lighting up together.
                float place = Mathf.Repeat(seconds / SparkleSeconds + letter * 0.61803399f, 1f) / SparkleLength;
                return _shades[place < 1f ? Shade(0.5f - 0.5f * Mathf.Cos(place * Mathf.PI * 2f)) : 0];
            default:
                return _letter;
        }
    }

    private static int Shade(float value) => Mathf.Clamp((int)(value * (Shades - 1) + 0.5f), 0, Shades - 1);

    public float LiftOf(int letter, float seconds) => Lifts ? Mathf.Sin((letter / WaveLetters - seconds / WaveSeconds) * Mathf.PI * 2f) * WaveHeight : 0f;

    /// <summary>The same colour mixed with white until it can be read on the menu.</summary>
    public static Color Readable(Color color)
    {
        Color linear = color.linear;
        float light = linear.r * 0.2126f + linear.g * 0.7152f + linear.b * 0.0722f;
        if (light < LeastLight)
        {
            linear = Color.Lerp(linear, Color.white, (LeastLight - light) / (1f - light));
        }
        color = linear.gamma;
        color.a = 1f;
        return color;
    }
}

/// <summary>How good a reading is, for the traffic light style.</summary>
public enum BasisReadingGrade
{
    None,
    Good,
    Fair,
    Poor,
}

/// <summary>Grades that change at most once a second, so a number on the edge between two does not flicker.</summary>
public struct BasisReadingGrades
{
    private const float HoldSeconds = 1f;
    private const int RoundTripGood = 80, RoundTripFair = 160;
    private const float FrameRateGood = 0.9f, FrameRateFair = 0.66f;

    private float _nextChange;

    public BasisReadingGrade FrameRate { get; private set; }
    public BasisReadingGrade LowestRate { get; private set; }
    public BasisReadingGrade RoundTrip { get; private set; }

    /// <summary>True when a grade is another one than before.</summary>
    public bool Update(in BasisReadings readings, float targetRate, float time)
    {
        if (time < _nextChange)
        {
            return false;
        }
        BasisReadingGrade frameRate = OfRate(readings.FrameRate, targetRate), lowest = OfRate(readings.LowestRate, targetRate);
        BasisReadingGrade roundTrip = readings.RoundTrip <= RoundTripGood ? BasisReadingGrade.Good : readings.RoundTrip <= RoundTripFair ? BasisReadingGrade.Fair : BasisReadingGrade.Poor;
        if (frameRate == FrameRate && lowest == LowestRate && roundTrip == RoundTrip)
        {
            return false;
        }
        FrameRate = frameRate;
        LowestRate = lowest;
        RoundTrip = roundTrip;
        _nextChange = time + HoldSeconds;
        return true;
    }

    public readonly BasisReadingGrade Of(BasisReadout readout)
    {
        switch (readout)
        {
            case BasisReadout.FrameRate:
            case BasisReadout.FrameTime:
                return FrameRate;
            case BasisReadout.LowHigh:
                return LowestRate;
            case BasisReadout.RoundTrip:
            case BasisReadout.OneWay:
                return RoundTrip;
            default:
                return BasisReadingGrade.None;
        }
    }

    private static BasisReadingGrade OfRate(float rate, float target) => target <= 0f || rate >= target * FrameRateGood ? BasisReadingGrade.Good : rate >= target * FrameRateFair ? BasisReadingGrade.Fair : BasisReadingGrade.Poor;
}

/// <summary>The slowest and the fastest second of the last minute, counted in whole seconds.</summary>
public sealed class BasisRateMinute
{
    private const int Seconds = 60;

    private readonly float[] _rates = new float[Seconds];
    private int _next, _count, _frames;
    private float _elapsed;

    /// <summary>Zero until the first second is over.</summary>
    public float Lowest { get; private set; }
    public float Highest { get; private set; }

    public void AddFrame(float seconds)
    {
        _frames++;
        _elapsed += seconds;
        if (_elapsed < 1f)
        {
            return;
        }
        _rates[_next] = _frames / _elapsed;
        _next = (_next + 1) % Seconds;
        _count = Math.Min(_count + 1, Seconds);
        _frames = 0;
        _elapsed = 0f;
        Lowest = Highest = _rates[0];
        for (int Index = 1; Index < _count; Index++)
        {
            Lowest = Math.Min(Lowest, _rates[Index]);
            Highest = Math.Max(Highest, _rates[Index]);
        }
    }
}
