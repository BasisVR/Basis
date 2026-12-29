using System;

/// <summary>What the line beside the title of the settings window can show.</summary>
[Flags]
public enum BasisReadout
{
    None = 0,
    Time = 1 << 0,
    RoundTrip = 1 << 1,
    OneWay = 1 << 2,
    Players = 1 << 3,
    FrameRate = 1 << 4,
    FrameTime = 1 << 5,
    NeedsServer = RoundTrip | OneWay | Players,
}

public struct BasisReadings
{
    public int Hour, Minute, Second;
    public bool Connected;
    public int RoundTrip, OneWay, Players, PlayerLimit;
    public float FrameRate;
}

/// <summary>Writes the readouts into a character buffer. Nothing is allocated after it is made.</summary>
public sealed class BasisHeaderLine
{
    public const int Capacity = 256;

    private char[] _text = new char[Capacity], _next = new char[Capacity];
    private readonly string _timeLabel;
    private int _index;

    public char[] Text => _text;
    public int Length { get; private set; }

    public BasisHeaderLine(string timeLabel)
    {
        _timeLabel = timeLabel ?? string.Empty;
    }

    /// <summary>False when the line reads the same as before.</summary>
    public bool Write(BasisReadout shown, in BasisReadings readings)
    {
        _index = 0;
        if (!readings.Connected)
        {
            shown &= ~BasisReadout.NeedsServer;
        }
        if ((shown & BasisReadout.Time) != 0)
        {
            Begin(_timeLabel);
            AppendTwoDigits(readings.Hour);
            Append(':');
            AppendTwoDigits(readings.Minute);
            Append(':');
            AppendTwoDigits(readings.Second);
        }
        if ((shown & BasisReadout.RoundTrip) != 0)
        {
            Begin("RTT:");
            Append(readings.RoundTrip);
        }
        if ((shown & BasisReadout.OneWay) != 0)
        {
            Begin("STT:");
            Append(readings.OneWay);
        }
        if ((shown & BasisReadout.Players) != 0)
        {
            Begin("CCU:");
            Append(readings.Players);
            if (readings.PlayerLimit > 0)
            {
                Append('/');
                Append(readings.PlayerLimit);
            }
        }
        if ((shown & BasisReadout.FrameRate) != 0)
        {
            Begin("FPS:");
            AppendHundredths(readings.FrameRate);
        }
        if ((shown & BasisReadout.FrameTime) != 0)
        {
            Begin("MS:");
            AppendHundredths(readings.FrameRate > 0f ? 1000f / readings.FrameRate : 0f);
        }

        if (_index == Length && new ReadOnlySpan<char>(_next, 0, _index).SequenceEqual(new ReadOnlySpan<char>(_text, 0, Length)))
        {
            return false;
        }
        (_text, _next) = (_next, _text);
        Length = _index;
        return true;
    }

    private void Begin(string label)
    {
        if (_index > 0)
        {
            Append(' ');
        }
        for (int Index = 0; Index < label.Length; Index++)
        {
            // A label of several words stays on one line.
            Append(label[Index] == ' ' ? '\u00A0' : label[Index]);
        }
    }

    private void Append(char value)
    {
        if (_index < Capacity)
        {
            _next[_index++] = value;
        }
    }

    private void AppendTwoDigits(int value)
    {
        Append((char)('0' + value / 10 % 10));
        Append((char)('0' + value % 10));
    }

    private void Append(int value)
    {
        if (value < 0)
        {
            Append('-');
            value = value == int.MinValue ? int.MaxValue : -value;
        }
        int scale = 1;
        while (value / scale >= 10)
        {
            scale *= 10;
        }
        for (; scale > 0; scale /= 10)
        {
            Append((char)('0' + value / scale % 10));
        }
    }

    private void AppendHundredths(float value)
    {
        int whole = (int)value;
        Append(whole);
        Append('.');
        AppendTwoDigits((int)((value - whole) * 100f));
    }
}
