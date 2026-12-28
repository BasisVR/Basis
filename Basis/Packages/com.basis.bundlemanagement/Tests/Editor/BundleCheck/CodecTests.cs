#nullable disable
using System;
using System.Text;

namespace Basis.BundleCheck.Tests
{
    public sealed class CodecTests
    {
        [Test]
        public void Lz4_RoundTrips()
        {
            Random random = new Random(3);
            foreach (int length in new[] { 0, 1, 4, 12, 13, 20, 300, 5000, 70000, 131072 })
            {
                for (int kind = 0; kind < 3; kind++)
                {
                    byte[] data = new byte[length], packed = new byte[Lz4Block.MaxEncodedLength(length)], back = new byte[length];
                    for (int index = 0; index < length; index++)
                    {
                        data[index] = kind == 0 ? (byte)0 : kind == 1 ? (byte)random.Next(256) : (byte)(random.Next(4) + index / 1000);
                    }
                    int size = Lz4Block.Encode(data, packed);
                    Expect.True(size > 0 && Lz4Block.TryDecode(packed.AsSpan(0, size), back) && data.AsSpan().SequenceEqual(back), length + " bytes of kind " + kind);
                    Expect.True(!Lz4Block.TryDecode(packed.AsSpan(0, size - 1), back) || length == 0, "a shorter input is refused");
                }
            }
        }

        [Test]
        public void Lz4_RefusesCopiesFromBeforeTheStart()
        {
            Expect.True(!Lz4Block.TryDecode(new byte[] { 0x10, 65, 2, 0, 0 }, new byte[5]), "distance past the start");
            Expect.True(!Lz4Block.TryDecode(new byte[] { 0x10, 65, 0, 0, 0 }, new byte[5]), "distance zero");
        }

        [Test]
        public void Hashes_GiveThePublishedValues()
        {
            Expect.Equal(0xCBF43926u, Crc32.Append(0, Encoding.ASCII.GetBytes("123456789")));
            Expect.Equal(Hex("a448017aaf21d8525fc10ae87aa6729d"), Digest("abc"));
            Expect.Equal(Hex("e33b4ddc9c38f2199c3e7b164fcc0536"), Digest("12345678901234567890123456789012345678901234567890123456789012345678901234567890"));
            Expect.Equal(Hex("7f498d4624c30160d8984701d306aa99"), XxHash128.Compute(ReadOnlySpan<byte>.Empty));
        }

        private static Hash128 Digest(string text)
        {
            Md4 hash = new Md4();
            hash.Append(Encoding.ASCII.GetBytes(text));
            return hash.Finish();
        }

        private static Hash128 Hex(string text)
        {
            byte[] bytes = new byte[16];
            for (int index = 0; index < 16; index++)
            {
                bytes[index] = System.Convert.ToByte(text.Substring(index * 2, 2), 16);
            }
            return new Hash128(bytes);
        }

        [Test]
        public void Crc_FollowsChanges()
        {
            Random random = new Random(4);
            byte[] data = new byte[9000];
            random.NextBytes(data);
            uint crc = Crc32.Append(0, data);
            for (int run = 0; run < 200; run++)
            {
                int at = random.Next(data.Length), length = Math.Min(random.Next(1, 300), data.Length - at);
                byte[] difference = new byte[length];
                random.NextBytes(difference);
                for (int index = 0; index < length; index++)
                {
                    data[at + index] ^= difference[index];
                }
                crc ^= Crc32.Change(difference, data.Length - at - length);
                Expect.Equal(Crc32.Append(0, data), crc, "run " + run);
            }
        }
    }
}
