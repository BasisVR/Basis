using System;
using System.Buffers.Binary;
using System.Text;

namespace Basis.BundleCheck
{
    /// <summary>Reads a part of an array; running past its end is a <see cref="BundleFormatException"/>.</summary>
    internal sealed class ByteReader
    {
        private readonly byte[] data;
        private readonly int start, end;
        private readonly bool bigEndian;
        private int position;

        public ByteReader(byte[] data, int start, int length, bool bigEndian)
        {
            this.data = data;
            this.start = start;
            end = start + length;
            position = start;
            this.bigEndian = bigEndian;
        }

        /// <summary>Counted from the start of the part.</summary>
        public int Position
        {
            get => position - start;
            set
            {
                if (value < 0 || value > end - start)
                {
                    throw new BundleFormatException("the bundle ends too early");
                }
                position = start + value;
            }
        }

        public int Left => end - position;

        private int Take(int count)
        {
            if (count < 0 || count > end - position)
            {
                throw new BundleFormatException("the bundle ends too early");
            }
            int at = position;
            position += count;
            return at;
        }

        public void Skip(int count) => Take(count);
        public void Align(int size) => Position = (Position + size - 1) / size * size;
        public byte Byte() => data[Take(1)];
        public ReadOnlySpan<byte> Bytes(int count) => data.AsSpan(Take(count), count);

        public ushort UInt16()
        {
            ReadOnlySpan<byte> bytes = Bytes(2);
            return bigEndian ? BinaryPrimitives.ReadUInt16BigEndian(bytes) : BinaryPrimitives.ReadUInt16LittleEndian(bytes);
        }

        public uint UInt32()
        {
            ReadOnlySpan<byte> bytes = Bytes(4);
            return bigEndian ? BinaryPrimitives.ReadUInt32BigEndian(bytes) : BinaryPrimitives.ReadUInt32LittleEndian(bytes);
        }

        public long Int64()
        {
            ReadOnlySpan<byte> bytes = Bytes(8);
            return bigEndian ? BinaryPrimitives.ReadInt64BigEndian(bytes) : BinaryPrimitives.ReadInt64LittleEndian(bytes);
        }

        public short Int16() => (short)UInt16();
        public int Int32() => (int)UInt32();

        /// <summary>A count of entries that take at least <paramref name="size"/> bytes each.</summary>
        public int Count(int size)
        {
            int count = Int32();
            if (count < 0 || count > Left / size)
            {
                throw new BundleFormatException("the bundle states an impossible count");
            }
            return count;
        }

        public ReadOnlySpan<byte> CStringBytes()
        {
            int length = data.AsSpan(position, end - position).IndexOf((byte)0);
            if (length < 0)
            {
                throw new BundleFormatException("the bundle ends inside a name");
            }
            ReadOnlySpan<byte> bytes = data.AsSpan(position, length);
            position += length + 1;
            return bytes;
        }

        public string CString() => Encoding.UTF8.GetString(CStringBytes());
    }

    /// <summary>Grows as needed; big-endian, as an archive's file list is.</summary>
    internal sealed class ByteWriter
    {
        private byte[] data;
        public int Length { get; private set; }
        public ReadOnlySpan<byte> Written => data.AsSpan(0, Length);

        public ByteWriter(int capacity)
        {
            data = new byte[capacity];
        }

        private Span<byte> Take(int count)
        {
            if (data.Length - Length < count)
            {
                Array.Resize(ref data, Math.Max(data.Length * 2, Length + count));
            }
            Span<byte> span = data.AsSpan(Length, count);
            Length += count;
            return span;
        }

        public void Zeros(int count) => Take(count).Clear();
        public void UInt16(ushort value) => BinaryPrimitives.WriteUInt16BigEndian(Take(2), value);
        public void UInt32(uint value) => BinaryPrimitives.WriteUInt32BigEndian(Take(4), value);
        public void Int32(int value) => BinaryPrimitives.WriteInt32BigEndian(Take(4), value);
        public void Int64(long value) => BinaryPrimitives.WriteInt64BigEndian(Take(8), value);

        public void CString(string text)
        {
            Encoding.UTF8.GetBytes(text, Take(Encoding.UTF8.GetByteCount(text)));
            Take(1)[0] = 0;
        }
    }
}
