using System;
using System.Buffers.Binary;

namespace Basis.BundleCheck
{
    /// <summary>The LZ4 block format, with every read and copy checked against both ends.</summary>
    public static class Lz4Block
    {
        private const int HashBits = 14, MinMatch = 4, LastLiterals = 5, MatchLimit = 12;

        /// <summary>Decodes a block that must give exactly <paramref name="output"/>.Length bytes; false when it is damaged.</summary>
        public static bool TryDecode(ReadOnlySpan<byte> input, Span<byte> output)
        {
            int from = 0, to = 0;
            while (from < input.Length)
            {
                int token = input[from++];
                int literals = token >> 4;
                if (literals == 15 && !ReadLength(input, ref from, ref literals))
                {
                    return false;
                }
                if (literals > input.Length - from || literals > output.Length - to)
                {
                    return false;
                }
                input.Slice(from, literals).CopyTo(output.Slice(to));
                from += literals;
                to += literals;
                if (from == input.Length)
                {
                    return to == output.Length;
                }
                if (input.Length - from < 2)
                {
                    return false;
                }
                int distance = input[from] | (input[from + 1] << 8);
                from += 2;
                int length = token & 15;
                if (length == 15 && !ReadLength(input, ref from, ref length))
                {
                    return false;
                }
                length += MinMatch;
                if (distance == 0 || distance > to || length > output.Length - to)
                {
                    return false;
                }
                CopyMatch(output, to, distance, length);
                to += length;
            }
            return to == output.Length;
        }

        internal static void CopyMatch(Span<byte> output, int to, int distance, int length)
        {
            if (distance == 1)
            {
                output.Slice(to, length).Fill(output[to - 1]);
                return;
            }
            // Each pass doubles what can be copied without overlap.
            int source = to - distance, available = distance;
            while (length > 0)
            {
                int count = Math.Min(available, length);
                output.Slice(source, count).CopyTo(output.Slice(to));
                to += count;
                length -= count;
                available += count;
            }
        }

        private static bool ReadLength(ReadOnlySpan<byte> input, ref int from, ref int length)
        {
            int value;
            do
            {
                if (from >= input.Length || length > int.MaxValue - 1024)
                {
                    return false;
                }
                value = input[from++];
                length += value;
            }
            while (value == 255);
            return true;
        }

        public static int MaxEncodedLength(int length) => length + length / 255 + 16;

        /// <summary>Encodes <paramref name="input"/>; returns the length, or 0 when it does not fit <paramref name="output"/>.</summary>
        public static int Encode(ReadOnlySpan<byte> input, Span<byte> output)
        {
            Span<int> heads = stackalloc int[1 << HashBits];
            heads.Fill(-1);
            int to = 0, anchor = 0, at = 0, limit = input.Length - MatchLimit, matchEnd = input.Length - LastLiterals, misses = 0;
            while (at < limit)
            {
                uint value = BinaryPrimitives.ReadUInt32LittleEndian(input.Slice(at));
                int slot = (int)((value * 2654435761u) >> (32 - HashBits));
                int match = heads[slot];
                heads[slot] = at;
                if (match < 0 || at - match > 65535 || BinaryPrimitives.ReadUInt32LittleEndian(input.Slice(match)) != value)
                {
                    at += 1 + (misses++ >> 6);
                    continue;
                }
                misses = 0;
                while (at > anchor && match > 0 && input[at - 1] == input[match - 1])
                {
                    at--;
                    match--;
                }
                int length = MinMatch;
                while (at + length < matchEnd && input[at + length] == input[match + length])
                {
                    length++;
                }
                if (!Write(input.Slice(anchor, at - anchor), at - match, length - MinMatch, output, ref to))
                {
                    return 0;
                }
                at += length;
                anchor = at;
            }
            return Write(input.Slice(anchor), 0, 0, output, ref to) ? to : 0;
        }

        private static bool Write(ReadOnlySpan<byte> literals, int distance, int length, Span<byte> output, ref int to)
        {
            if (literals.Length + literals.Length / 255 + length / 255 + 8 > output.Length - to)
            {
                return false;
            }
            int token = to++;
            output[token] = (byte)((Math.Min(literals.Length, 15) << 4) | (distance == 0 ? 0 : Math.Min(length, 15)));
            WriteLength(literals.Length, output, ref to);
            literals.CopyTo(output.Slice(to));
            to += literals.Length;
            if (distance != 0)
            {
                output[to++] = (byte)distance;
                output[to++] = (byte)(distance >> 8);
                WriteLength(length, output, ref to);
            }
            return true;
        }

        private static void WriteLength(int length, Span<byte> output, ref int to)
        {
            if (length < 15)
            {
                return;
            }
            length -= 15;
            while (length >= 255)
            {
                output[to++] = 255;
                length -= 255;
            }
            output[to++] = (byte)length;
        }
    }
}
