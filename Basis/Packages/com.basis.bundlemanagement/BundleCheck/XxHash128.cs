using System;
using System.Buffers.Binary;

namespace Basis.BundleCheck
{
    /// <summary>XXH3 with 128 bits, seed 0 and the default secret: the hash of a stored type tree (file formats 23 and later).</summary>
    internal static class XxHash128
    {
        private const uint Prime32A = 0x9E3779B1, Prime32B = 0x85EBCA77, Prime32C = 0xC2B2AE3D;
        private const ulong Prime64A = 0x9E3779B185EBCA87, Prime64B = 0xC2B2AE3D27D4EB4F, Prime64C = 0x165667B19E3779F9, Prime64D = 0x85EBCA77C2B2AE63, Prime64E = 0x27D4EB2F165667C5;
        private const ulong MixA = 0x165667919E3779F9, MixB = 0x9FB21C651E98DF25;
        private const int StripeLength = 64, SecretStep = 8;

        private static ReadOnlySpan<byte> Secret => new byte[]
        {
            0xb8, 0xfe, 0x6c, 0x39, 0x23, 0xa4, 0x4b, 0xbe, 0x7c, 0x01, 0x81, 0x2c, 0xf7, 0x21, 0xad, 0x1c, 0xde, 0xd4, 0x6d, 0xe9, 0x83, 0x90, 0x97, 0xdb, 0x72, 0x40, 0xa4, 0xa4, 0xb7, 0xb3, 0x67, 0x1f,
            0xcb, 0x79, 0xe6, 0x4e, 0xcc, 0xc0, 0xe5, 0x78, 0x82, 0x5a, 0xd0, 0x7d, 0xcc, 0xff, 0x72, 0x21, 0xb8, 0x08, 0x46, 0x74, 0xf7, 0x43, 0x24, 0x8e, 0xe0, 0x35, 0x90, 0xe6, 0x81, 0x3a, 0x26, 0x4c,
            0x3c, 0x28, 0x52, 0xbb, 0x91, 0xc3, 0x00, 0xcb, 0x88, 0xd0, 0x65, 0x8b, 0x1b, 0x53, 0x2e, 0xa3, 0x71, 0x64, 0x48, 0x97, 0xa2, 0x0d, 0xf9, 0x4e, 0x38, 0x19, 0xef, 0x46, 0xa9, 0xde, 0xac, 0xd8,
            0xa8, 0xfa, 0x76, 0x3f, 0xe3, 0x9c, 0x34, 0x3f, 0xf9, 0xdc, 0xbb, 0xc7, 0xc7, 0x0b, 0x4f, 0x1d, 0x8a, 0x51, 0xe0, 0x4b, 0xcd, 0xb4, 0x59, 0x31, 0xc8, 0x9f, 0x7e, 0xc9, 0xd9, 0x78, 0x73, 0x64,
            0xea, 0xc5, 0xac, 0x83, 0x34, 0xd3, 0xeb, 0xc3, 0xc5, 0x81, 0xa0, 0xff, 0xfa, 0x13, 0x63, 0xeb, 0x17, 0x0d, 0xdd, 0x51, 0xb7, 0xf0, 0xda, 0x49, 0xd3, 0x16, 0x55, 0x26, 0x29, 0xd4, 0x68, 0x9e,
            0x2b, 0x16, 0xbe, 0x58, 0x7d, 0x47, 0xa1, 0xfc, 0x8f, 0xf8, 0xb8, 0xd1, 0x7a, 0xd0, 0x31, 0xce, 0x45, 0xcb, 0x3a, 0x8f, 0x95, 0x16, 0x04, 0x28, 0xaf, 0xd7, 0xfb, 0xca, 0xbb, 0x4b, 0x40, 0x7e,
        };

        private static ulong Read64(ReadOnlySpan<byte> data, int at) => BinaryPrimitives.ReadUInt64LittleEndian(data.Slice(at));
        private static uint Read32(ReadOnlySpan<byte> data, int at) => BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(at));

        private static ulong Multiply(ulong left, ulong right, out ulong high)
        {
            ulong leftLow = (uint)left, leftHigh = left >> 32, rightLow = (uint)right, rightHigh = right >> 32;
            ulong low = leftLow * rightLow, middleA = leftHigh * rightLow, middleB = leftLow * rightHigh;
            ulong middle = (low >> 32) + (uint)middleA + (uint)middleB;
            high = leftHigh * rightHigh + (middleA >> 32) + (middleB >> 32) + (middle >> 32);
            return (middle << 32) | (uint)low;
        }

        private static ulong Fold(ulong left, ulong right)
        {
            ulong low = Multiply(left, right, out ulong high);
            return low ^ high;
        }

        private static ulong Avalanche(ulong hash)
        {
            hash ^= hash >> 37;
            hash *= MixA;
            return hash ^ (hash >> 32);
        }

        private static ulong AvalancheOld(ulong hash)
        {
            hash ^= hash >> 33;
            hash *= Prime64B;
            hash ^= hash >> 29;
            hash *= Prime64C;
            return hash ^ (hash >> 32);
        }

        private static ulong Mix16(ReadOnlySpan<byte> data, int at, ReadOnlySpan<byte> secret, int key)
        {
            return Fold(Read64(data, at) ^ Read64(secret, key), Read64(data, at + 8) ^ Read64(secret, key + 8));
        }

        /// <summary>The hash with its bytes in the order the engine stores them.</summary>
        public static Hash128 Compute(ReadOnlySpan<byte> data)
        {
            ReadOnlySpan<byte> secret = Secret;
            int length = data.Length;
            ulong low, high;
            if (length == 0)
            {
                low = AvalancheOld(Read64(secret, 64) ^ Read64(secret, 72));
                high = AvalancheOld(Read64(secret, 80) ^ Read64(secret, 88));
            }
            else if (length <= 3)
            {
                uint combined = ((uint)data[0] << 16) | ((uint)data[length >> 1] << 24) | data[length - 1] | ((uint)length << 8);
                uint swapped = BinaryPrimitives.ReverseEndianness(combined);
                swapped = (swapped << 13) | (swapped >> 19);
                low = AvalancheOld(combined ^ (ulong)(Read32(secret, 0) ^ Read32(secret, 4)));
                high = AvalancheOld(swapped ^ (ulong)(Read32(secret, 8) ^ Read32(secret, 12)));
            }
            else if (length <= 8)
            {
                ulong keyed = (Read32(data, 0) + ((ulong)Read32(data, length - 4) << 32)) ^ Read64(secret, 16) ^ Read64(secret, 24);
                low = Multiply(keyed, Prime64A + ((ulong)length << 2), out high);
                high += low << 1;
                low ^= high >> 3;
                low ^= low >> 35;
                low *= MixB;
                low ^= low >> 28;
                high = Avalanche(high);
            }
            else if (length <= 16)
            {
                ulong first = Read64(data, 0), last = Read64(data, length - 8);
                ulong middle = Multiply(first ^ last ^ Read64(secret, 32) ^ Read64(secret, 40), Prime64A, out ulong middleHigh);
                middle += (ulong)(length - 1) << 54;
                last ^= Read64(secret, 48) ^ Read64(secret, 56);
                middleHigh += last + (uint)last * (ulong)(Prime32B - 1);
                middle ^= BinaryPrimitives.ReverseEndianness(middleHigh);
                low = Multiply(middle, Prime64B, out high);
                high += middleHigh * Prime64B;
                low = Avalanche(low);
                high = Avalanche(high);
            }
            else if (length <= 240)
            {
                ulong first = (ulong)length * Prime64A, second = 0;
                if (length <= 128)
                {
                    for (int index = (length - 1) / 32; index >= 0; index--)
                    {
                        Mix32(ref first, ref second, data, index * 16, length - 16 * (index + 1), secret, index * 32);
                    }
                }
                else
                {
                    int rounds = length / 32;
                    for (int index = 0; index < 4; index++)
                    {
                        Mix32(ref first, ref second, data, index * 32, index * 32 + 16, secret, index * 32);
                    }
                    first = Avalanche(first);
                    second = Avalanche(second);
                    for (int index = 4; index < rounds; index++)
                    {
                        Mix32(ref first, ref second, data, index * 32, index * 32 + 16, secret, 3 + (index - 4) * 32);
                    }
                    Mix32(ref first, ref second, data, length - 16, length - 32, secret, 136 - 17 - 16);
                }
                low = Avalanche(first + second);
                high = 0UL - Avalanche(first * Prime64A + second * Prime64D + (ulong)length * Prime64B);
            }
            else
            {
                Long(data, secret, out low, out high);
            }
            return new Hash128(low, high);
        }

        private static void Mix32(ref ulong first, ref ulong second, ReadOnlySpan<byte> data, int left, int right, ReadOnlySpan<byte> secret, int key)
        {
            first += Mix16(data, left, secret, key);
            first ^= Read64(data, right) + Read64(data, right + 8);
            second += Mix16(data, right, secret, key + 16);
            second ^= Read64(data, left) + Read64(data, left + 8);
        }

        private static void Long(ReadOnlySpan<byte> data, ReadOnlySpan<byte> secret, out ulong low, out ulong high)
        {
            Span<ulong> lanes = stackalloc ulong[8] { Prime32C, Prime64A, Prime64B, Prime64C, Prime64D, Prime32B, Prime64E, Prime32A };
            int stripes = (secret.Length - StripeLength) / SecretStep;
            int blockLength = StripeLength * stripes;
            int blocks = (data.Length - 1) / blockLength;
            for (int block = 0; block < blocks; block++)
            {
                for (int stripe = 0; stripe < stripes; stripe++)
                {
                    Accumulate(lanes, data.Slice(block * blockLength + stripe * StripeLength), secret.Slice(stripe * SecretStep));
                }
                ReadOnlySpan<byte> key = secret.Slice(secret.Length - StripeLength);
                for (int lane = 0; lane < 8; lane++)
                {
                    ulong value = lanes[lane];
                    lanes[lane] = (value ^ (value >> 47) ^ Read64(key, lane * 8)) * Prime32A;
                }
            }
            int left = (data.Length - 1 - blockLength * blocks) / StripeLength;
            for (int stripe = 0; stripe < left; stripe++)
            {
                Accumulate(lanes, data.Slice(blocks * blockLength + stripe * StripeLength), secret.Slice(stripe * SecretStep));
            }
            Accumulate(lanes, data.Slice(data.Length - StripeLength), secret.Slice(secret.Length - StripeLength - 7));
            low = Merge(lanes, secret.Slice(11), (ulong)data.Length * Prime64A);
            high = Merge(lanes, secret.Slice(secret.Length - StripeLength - 11), ~((ulong)data.Length * Prime64B));
        }

        private static void Accumulate(Span<ulong> lanes, ReadOnlySpan<byte> stripe, ReadOnlySpan<byte> key)
        {
            for (int lane = 0; lane < 8; lane++)
            {
                ulong value = Read64(stripe, lane * 8);
                ulong keyed = value ^ Read64(key, lane * 8);
                lanes[lane ^ 1] += value;
                lanes[lane] += (uint)keyed * (keyed >> 32);
            }
        }

        private static ulong Merge(Span<ulong> lanes, ReadOnlySpan<byte> key, ulong start)
        {
            for (int pair = 0; pair < 4; pair++)
            {
                start += Fold(lanes[pair * 2] ^ Read64(key, pair * 16), lanes[pair * 2 + 1] ^ Read64(key, pair * 16 + 8));
            }
            return Avalanche(start);
        }
    }
}
