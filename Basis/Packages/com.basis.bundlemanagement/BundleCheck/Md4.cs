using System;
using System.Buffers.Binary;

namespace Basis.BundleCheck
{
    /// <summary>MD4 (RFC 1320): the hash the engine names type layouts by.</summary>
    internal sealed class Md4
    {
        private readonly byte[] block = new byte[64];
        private readonly uint[] words = new uint[16];
        private uint a, b, c, d;
        private long length;

        public Md4() => Reset();

        public void Reset()
        {
            a = 0x67452301;
            b = 0xEFCDAB89;
            c = 0x98BADCFE;
            d = 0x10325476;
            length = 0;
        }

        public void Append(ReadOnlySpan<byte> data)
        {
            int used = (int)(length & 63);
            length += data.Length;
            while (data.Length > 0)
            {
                int count = Math.Min(64 - used, data.Length);
                data.Slice(0, count).CopyTo(block.AsSpan(used));
                data = data.Slice(count);
                used += count;
                if (used == 64)
                {
                    Transform();
                    used = 0;
                }
            }
        }

        public void Append(int value)
        {
            Span<byte> bytes = stackalloc byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
            Append(bytes);
        }

        public Hash128 Finish()
        {
            long bits = length * 8;
            int used = (int)(length & 63);
            Span<byte> tail = stackalloc byte[72];
            tail.Clear();
            tail[0] = 0x80;
            int padding = (used < 56 ? 56 : 120) - used;
            BinaryPrimitives.WriteInt64LittleEndian(tail.Slice(padding), bits);
            Append(tail.Slice(0, padding + 8));
            Span<byte> hash = stackalloc byte[16];
            BinaryPrimitives.WriteUInt32LittleEndian(hash, a);
            BinaryPrimitives.WriteUInt32LittleEndian(hash.Slice(4), b);
            BinaryPrimitives.WriteUInt32LittleEndian(hash.Slice(8), c);
            BinaryPrimitives.WriteUInt32LittleEndian(hash.Slice(12), d);
            return new Hash128(hash);
        }

        private static uint Rotate(uint value, int bits) => (value << bits) | (value >> (32 - bits));

        private void Transform()
        {
            uint[] x = words;
            for (int index = 0; index < 16; index++)
            {
                x[index] = BinaryPrimitives.ReadUInt32LittleEndian(block.AsSpan(index * 4));
            }
            uint a0 = a, b0 = b, c0 = c, d0 = d;
            for (int i = 0; i < 16; i += 4)
            {
                a = Rotate(a + ((b & c) | (~b & d)) + x[i], 3);
                d = Rotate(d + ((a & b) | (~a & c)) + x[i + 1], 7);
                c = Rotate(c + ((d & a) | (~d & b)) + x[i + 2], 11);
                b = Rotate(b + ((c & d) | (~c & a)) + x[i + 3], 19);
            }
            for (int i = 0; i < 4; i++)
            {
                a = Rotate(a + ((b & c) | (b & d) | (c & d)) + x[i] + 0x5A827999, 3);
                d = Rotate(d + ((a & b) | (a & c) | (b & c)) + x[i + 4] + 0x5A827999, 5);
                c = Rotate(c + ((d & a) | (d & b) | (a & b)) + x[i + 8] + 0x5A827999, 9);
                b = Rotate(b + ((c & d) | (c & a) | (d & a)) + x[i + 12] + 0x5A827999, 13);
            }
            for (int step = 0; step < 4; step++)
            {
                int i = ((step & 1) << 1) | (step >> 1);
                a = Rotate(a + (b ^ c ^ d) + x[i] + 0x6ED9EBA1, 3);
                d = Rotate(d + (a ^ b ^ c) + x[i + 8] + 0x6ED9EBA1, 9);
                c = Rotate(c + (d ^ a ^ b) + x[i + 4] + 0x6ED9EBA1, 11);
                b = Rotate(b + (c ^ d ^ a) + x[i + 12] + 0x6ED9EBA1, 15);
            }
            a += a0;
            b += b0;
            c += c0;
            d += d0;
        }
    }
}
