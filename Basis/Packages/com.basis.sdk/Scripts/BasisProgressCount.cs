using System;
using System.Globalization;

public readonly struct BasisProgressCount : IEquatable<BasisProgressCount>
{
    private const double Kilobyte = 1024d, Megabyte = 1024d * 1024d, Gigabyte = 1024d * 1024d * 1024d;
    public readonly long Done;
    public readonly long Total;
    public readonly bool IsBytes;

    private BasisProgressCount(long done, long total, bool isBytes)
    {
        Total = Math.Max(0L, total);
        Done = Math.Clamp(done, 0L, Total);
        IsBytes = isBytes;
    }

    public bool HasTotal => Total > 0L;
    public float Percentage => Total > 0L ? (float)(100d * Done / Total) : 0f;
    public static BasisProgressCount Items(long done, long total) => new BasisProgressCount(done, total, false);
    public static BasisProgressCount Bytes(long done, long total) => new BasisProgressCount(done, total, true);
    public bool Equals(BasisProgressCount other) => Done == other.Done && Total == other.Total && IsBytes == other.IsBytes;
    public override bool Equals(object other) => other is BasisProgressCount count && Equals(count);
    public override int GetHashCode() => HashCode.Combine(Done, Total, IsBytes);

    public override string ToString()
    {
        if (!IsBytes)
        {
            return Done.ToString(CultureInfo.InvariantCulture) + "/" + Total.ToString(CultureInfo.InvariantCulture);
        }
        if (Total >= Gigabyte)
        {
            return Pair(Gigabyte, "0.00", " GB");
        }
        if (Total >= Megabyte)
        {
            return Pair(Megabyte, "0.0", " MB");
        }
        return Total >= Kilobyte ? Pair(Kilobyte, "0", " KB") : Pair(1d, "0", " B");
    }

    private string Pair(double unit, string format, string suffix)
    {
        return (Done / unit).ToString(format, CultureInfo.InvariantCulture) + "/" + (Total / unit).ToString(format, CultureInfo.InvariantCulture) + suffix;
    }
}
