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
    Session = 1 << 6,
    LowHigh = 1 << 7,
    HalfDayClock = 1 << 8,
    Seconds = 1 << 9,
    NeedsServer = RoundTrip | OneWay | Players,
    /// <summary>Only say how the time is written, and show nothing of their own.</summary>
    ClockForm = HalfDayClock | Seconds,
}

public struct BasisReadings
{
    public int Hour, Minute, Second;
    public bool Connected;
    public int RoundTrip, OneWay, Players, PlayerLimit;
    public int SessionSeconds;
    public float FrameRate, LowestRate, HighestRate;
}

/// <summary>Writes the readouts into a character buffer. Nothing is allocated after it is made.</summary>
public sealed class BasisHeaderLine
{
    public const int Capacity = 256;
    private const int Items = 8;

    private char[] _text = new char[Capacity], _next = new char[Capacity];
    private readonly string _timeLabel, _sessionLabel;
    private readonly int[] _ends = new int[Items];
    private readonly BasisReadout[] _items = new BasisReadout[Items];
    private int _index, _count;

    public char[] Text => _text;
    public int Length { get; private set; }

    public BasisHeaderLine(string timeLabel, string sessionLabel)
    {
        _sessionLabel = sessionLabel ?? string.Empty;
        _timeLabel = timeLabel ?? string.Empty;
    }

    /// <summary>False when the line reads the same as before.</summary>
    public bool Write(BasisReadout shown, in BasisReadings readings)
    {
        _index = _count = 0;
        if (!readings.Connected)
        {
            shown &= ~BasisReadout.NeedsServer;
        }
        if ((shown & BasisReadout.Time) != 0)
        {
            Begin(BasisReadout.Time, _timeLabel);
            bool halfDay = (shown & BasisReadout.HalfDayClock) != 0;
            if (halfDay)
            {
                Append((readings.Hour + 11) % 12 + 1);
            }
            else
            {
                AppendTwoDigits(readings.Hour);
            }
            Append(':');
            AppendTwoDigits(readings.Minute);
            if ((shown & BasisReadout.Seconds) != 0)
            {
                Append(':');
                AppendTwoDigits(readings.Second);
            }
            if (halfDay)
            {
                Append('\u00A0');
                Append(readings.Hour < 12 ? 'A' : 'P');
                Append('M');
            }
        }
        if ((shown & BasisReadout.Session) != 0)
        {
            Begin(BasisReadout.Session, _sessionLabel);
            int minutes = readings.SessionSeconds / 60;
            Append(minutes / 60);
            Append(':');
            AppendTwoDigits(minutes % 60);
            Append(':');
            AppendTwoDigits(readings.SessionSeconds % 60);
        }
        if ((shown & BasisReadout.RoundTrip) != 0)
        {
            Begin(BasisReadout.RoundTrip, "RTT:");
            Append(readings.RoundTrip);
        }
        if ((shown & BasisReadout.OneWay) != 0)
        {
            Begin(BasisReadout.OneWay, "STT:");
            Append(readings.OneWay);
        }
        if ((shown & BasisReadout.Players) != 0)
        {
            Begin(BasisReadout.Players, "CCU:");
            Append(readings.Players);
            if (readings.PlayerLimit > 0)
            {
                Append('/');
                Append(readings.PlayerLimit);
            }
        }
        if ((shown & BasisReadout.FrameRate) != 0)
        {
            Begin(BasisReadout.FrameRate, "FPS:");
            AppendHundredths(readings.FrameRate);
        }
        if ((shown & BasisReadout.LowHigh) != 0 && readings.LowestRate > 0f)
        {
            Begin(BasisReadout.LowHigh, "LOW:");
            Append((int)(readings.LowestRate + 0.5f));
            Append("\u00A0HIGH:");
            Append((int)(readings.HighestRate + 0.5f));
        }
        if ((shown & BasisReadout.FrameTime) != 0)
        {
            Begin(BasisReadout.FrameTime, "MS:");
            AppendHundredths(readings.FrameRate > 0f ? 1000f / readings.FrameRate : 0f);
        }

        if (_count > 0)
        {
            _ends[_count - 1] = _index;
        }
        if (_index == Length && new ReadOnlySpan<char>(_next, 0, _index).SequenceEqual(new ReadOnlySpan<char>(_text, 0, Length)))
        {
            return false;
        }
        (_text, _next) = (_next, _text);
        Length = _index;
        return true;
    }

    /// <summary>What a character of the line belongs to.</summary>
    public BasisReadout ItemAt(int character)
    {
        for (int Index = 0; Index < _count; Index++)
        {
            if (character < _ends[Index])
            {
                return _items[Index];
            }
        }
        return BasisReadout.None;
    }

    private void Begin(BasisReadout item, string label)
    {
        if (_count > 0)
        {
            Append(' ');
            _ends[_count - 1] = _index;
        }
        _items[_count++] = item;
        Append(label);
    }

    private void Append(string label)
    {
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
