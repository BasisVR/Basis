using System;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace Basis.BundleCheck
{
    /// <summary>
    /// Decodes a raw LZMA stream: five property bytes, then the data, without a length. The output goes out in chunks, so only
    /// the part that copies can still reach is held.
    /// </summary>
    public static class LzmaBlock
    {
        private const int States = 12, PositionStates = 16, LengthTree = 256, LongestMatch = 273, MaxReach = 1 << 28;
        private const uint Top = 1u << 24;

        // Kept in locals of the main loop: the state changes with every bit.
        private ref struct Coder
        {
            public ReadOnlySpan<byte> Input;
            public int From;
            public uint Range, Code;
            public bool Truncated;
        }

        /// <summary>Takes the next bytes of the output: all chunks but the last have the size that was asked for.</summary>
        public delegate void Chunk(ReadOnlySpan<byte> data);

        /// <summary>Decodes exactly <paramref name="size"/> bytes; false when the data is damaged.</summary>
        public static bool TryDecode(byte[] input, int from, int length, long size, int chunkSize, Chunk output)
        {
            if (from < 0 || length < 10 || length > input.Length - from || size < 0)
            {
                return false;
            }
            int properties = input[from];
            long reach = Math.Min(Math.Max(4096, (long)BinaryPrimitives.ReadUInt32LittleEndian(input.AsSpan(from + 1))), size);
            if (properties >= 9 * 5 * 5 || reach > MaxReach)
            {
                return false;
            }
            // Twice the reach, so that moving the window back costs no more than one copy of every byte.
            long window = Math.Min(size, reach + Math.Max(reach, 8L * chunkSize));
            window = (window + chunkSize - 1) / chunkSize * chunkSize + LongestMatch;
            return Decode(input.AsSpan(from + 5, length - 5), properties, new byte[window], (int)reach, size, chunkSize, output);
        }

        private static ushort[] Model(int count)
        {
            ushort[] model = new ushort[count];
            Array.Fill(model, (ushort)1024);
            return model;
        }

        private static void Refill(ref Coder coder)
        {
            coder.Range <<= 8;
            coder.Code <<= 8;
            if (coder.From < coder.Input.Length)
            {
                coder.Code |= coder.Input[coder.From++];
            }
            else
            {
                coder.Truncated = true;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int Bit(ref Coder coder, ref ushort model)
        {
            uint value = model, bound = (coder.Range >> 11) * value;
            int bit;
            if (coder.Code < bound)
            {
                coder.Range = bound;
                model = (ushort)(value + ((2048 - value) >> 5));
                bit = 0;
            }
            else
            {
                coder.Range -= bound;
                coder.Code -= bound;
                model = (ushort)(value - (value >> 5));
                bit = 1;
            }
            if (coder.Range < Top)
            {
                Refill(ref coder);
            }
            return bit;
        }

        private static int Tree(ref Coder coder, ushort[] models, int start, int bits)
        {
            int symbol = 1;
            for (int index = 0; index < bits; index++)
            {
                symbol = (symbol << 1) | Bit(ref coder, ref models[start + symbol]);
            }
            return symbol - (1 << bits);
        }

        private static int ReverseTree(ref Coder coder, ushort[] models, int start, int bits)
        {
            int symbol = 1, result = 0;
            for (int index = 0; index < bits; index++)
            {
                int bit = Bit(ref coder, ref models[start + symbol]);
                symbol = (symbol << 1) | bit;
                result |= bit << index;
            }
            return result;
        }

        private static uint Direct(ref Coder coder, int bits)
        {
            uint result = 0;
            for (; bits > 0; bits--)
            {
                coder.Range >>= 1;
                uint mask = 0 - ((coder.Code - coder.Range) >> 31);
                coder.Code -= coder.Range & ~mask;
                result = (result << 1) | (1 - (mask & 1));
                if (coder.Range < Top)
                {
                    Refill(ref coder);
                }
            }
            return result;
        }

        private static int Length(ref Coder coder, ushort[] choice, ushort[] low, ushort[] middle, ushort[] high, int positionState)
        {
            if (Bit(ref coder, ref choice[0]) == 0)
            {
                return Tree(ref coder, low, positionState << 3, 3);
            }
            return Bit(ref coder, ref choice[1]) == 0 ? 8 + Tree(ref coder, middle, positionState << 3, 3) : 16 + Tree(ref coder, high, 0, 8);
        }

        private static bool Decode(ReadOnlySpan<byte> input, int properties, Span<byte> output, int reach, long size, int chunkSize, Chunk chunks)
        {
            int literalContext = properties % 9, literalPosition = properties / 9 % 5, positionBits = properties / 45;
            if (input[0] != 0)
            {
                return false;
            }
            Coder coder = new Coder { Input = input, From = 5, Range = 0xFFFFFFFF, Code = BinaryPrimitives.ReadUInt32BigEndian(input.Slice(1)) };
            ushort[] literal = Model(0x300 << (literalContext + literalPosition));
            ushort[] isMatch = Model(States * PositionStates), isRep = Model(States), isRep0 = Model(States), isRep1 = Model(States), isRep2 = Model(States), isRepLong = Model(States * PositionStates);
            ushort[] slots = Model(4 * 64), special = Model(128), align = Model(16);
            ushort[] choice = Model(2), low = Model(PositionStates * 8), middle = Model(PositionStates * 8), high = Model(LengthTree);
            ushort[] repChoice = Model(2), repLow = Model(PositionStates * 8), repMiddle = Model(PositionStates * 8), repHigh = Model(LengthTree);
            int positionMask = (1 << positionBits) - 1, literalMask = (1 << literalPosition) - 1;
            int state = 0, position = 0, sent = 0;
            // The place of the window in the whole output; it only moves by whole chunks, which keeps the low bits of a position.
            long start = 0;
            uint rep0 = 0, rep1 = 0, rep2 = 0, rep3 = 0;
            while (start + position < size)
            {
                if (coder.Truncated)
                {
                    return false;
                }
                while (position - sent >= chunkSize)
                {
                    chunks(output.Slice(sent, chunkSize));
                    sent += chunkSize;
                }
                if (position > output.Length - LongestMatch)
                {
                    int gone = Math.Min((position - reach) / chunkSize * chunkSize, sent);
                    output.Slice(gone, position - gone).CopyTo(output);
                    position -= gone;
                    sent -= gone;
                    start += gone;
                }
                int positionState = position & positionMask;
                if (Bit(ref coder, ref isMatch[state * PositionStates + positionState]) == 0)
                {
                    int previous = position > 0 ? output[position - 1] : 0;
                    int models = 0x300 * (((position & literalMask) << literalContext) + (previous >> (8 - literalContext)));
                    int symbol = 1;
                    if (state >= 7)
                    {
                        int matched = output[position - (int)rep0 - 1];
                        do
                        {
                            int matchBit = (matched >> 7) & 1;
                            matched <<= 1;
                            int bit = Bit(ref coder, ref literal[models + ((1 + matchBit) << 8) + symbol]);
                            symbol = (symbol << 1) | bit;
                            if (matchBit != bit)
                            {
                                break;
                            }
                        }
                        while (symbol < 0x100);
                    }
                    while (symbol < 0x100)
                    {
                        symbol = (symbol << 1) | Bit(ref coder, ref literal[models + symbol]);
                    }
                    output[position++] = (byte)symbol;
                    state = state < 4 ? 0 : state < 10 ? state - 3 : state - 6;
                    continue;
                }
                int length;
                if (Bit(ref coder, ref isRep[state]) != 0)
                {
                    if (position == 0)
                    {
                        return false;
                    }
                    if (Bit(ref coder, ref isRep0[state]) == 0)
                    {
                        if (Bit(ref coder, ref isRepLong[state * PositionStates + positionState]) == 0)
                        {
                            state = state < 7 ? 9 : 11;
                            if (rep0 >= (uint)position)
                            {
                                return false;
                            }
                            output[position] = output[position - (int)rep0 - 1];
                            position++;
                            continue;
                        }
                    }
                    else
                    {
                        uint distance;
                        if (Bit(ref coder, ref isRep1[state]) == 0)
                        {
                            distance = rep1;
                        }
                        else
                        {
                            if (Bit(ref coder, ref isRep2[state]) == 0)
                            {
                                distance = rep2;
                            }
                            else
                            {
                                distance = rep3;
                                rep3 = rep2;
                            }
                            rep2 = rep1;
                        }
                        rep1 = rep0;
                        rep0 = distance;
                    }
                    length = Length(ref coder, repChoice, repLow, repMiddle, repHigh, positionState);
                    state = state < 7 ? 8 : 11;
                }
                else
                {
                    rep3 = rep2;
                    rep2 = rep1;
                    rep1 = rep0;
                    length = Length(ref coder, choice, low, middle, high, positionState);
                    state = state < 7 ? 7 : 10;
                    int slot = Tree(ref coder, slots, Math.Min(length, 3) * 64, 6);
                    if (slot < 4)
                    {
                        rep0 = (uint)slot;
                    }
                    else
                    {
                        int bits = (slot >> 1) - 1;
                        rep0 = (uint)(2 | (slot & 1)) << bits;
                        if (slot < 14)
                        {
                            rep0 += (uint)ReverseTree(ref coder, special, (int)rep0 - slot, bits);
                        }
                        else
                        {
                            rep0 += Direct(ref coder, bits - 4) << 4;
                            rep0 += (uint)ReverseTree(ref coder, align, 0, 4);
                        }
                    }
                    if (rep0 == 0xFFFFFFFF)
                    {
                        return false;
                    }
                }
                length += 2;
                if (rep0 >= (uint)position || length > size - start - position)
                {
                    return false;
                }
                Lz4Block.CopyMatch(output, position, (int)rep0 + 1, length);
                position += length;
            }
            if (coder.Truncated)
            {
                return false;
            }
            while (sent < position)
            {
                int count = Math.Min(chunkSize, position - sent);
                chunks(output.Slice(sent, count));
                sent += count;
            }
            return true;
        }
    }
}
