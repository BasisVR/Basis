using System;

namespace Basis.BundleCheck
{
    /// <summary>
    /// CRC-32 (reflected 0xEDB88320), as the engine records it over a bundle's unpacked data. The checksum is linear, so that of
    /// changed data follows from the old one and the changed bytes alone (<see cref="Change"/>).
    /// </summary>
    public static class Crc32
    {
        private const uint Polynomial = 0xEDB88320;
        private static readonly uint[] Tables = CreateTables();
        private static readonly uint[] ZeroBytePowers = CreatePowers();

        private static uint[] CreateTables()
        {
            uint[] tables = new uint[8 * 256];
            for (uint value = 0; value < 256; value++)
            {
                uint crc = value;
                for (int bit = 0; bit < 8; bit++)
                {
                    crc = (crc & 1) != 0 ? (crc >> 1) ^ Polynomial : crc >> 1;
                }
                tables[value] = crc;
            }
            for (int index = 256; index < tables.Length; index++)
            {
                uint previous = tables[index - 256];
                tables[index] = (previous >> 8) ^ tables[previous & 0xFF];
            }
            return tables;
        }

        // x^(8 * 2^n) modulo the polynomial
        private static uint[] CreatePowers()
        {
            uint[] powers = new uint[64];
            uint power = 1u << 30;
            for (int index = 0; index < 3; index++)
            {
                power = Multiply(power, power);
            }
            for (int index = 0; index < powers.Length; index++)
            {
                powers[index] = power;
                power = Multiply(power, power);
            }
            return powers;
        }

        private static uint Multiply(uint left, uint right)
        {
            uint product = 0;
            for (uint bit = 1u << 31; bit != 0; bit >>= 1)
            {
                if ((left & bit) != 0)
                {
                    product ^= right;
                }
                right = (right & 1) != 0 ? (right >> 1) ^ Polynomial : right >> 1;
            }
            return product;
        }

        private static uint Raw(uint crc, ReadOnlySpan<byte> data)
        {
            uint[] tables = Tables;
            int at = 0;
            for (; at + 8 <= data.Length; at += 8)
            {
                uint low = crc ^ (uint)(data[at] | (data[at + 1] << 8) | (data[at + 2] << 16) | (data[at + 3] << 24));
                crc = tables[0x700 + (low & 0xFF)] ^ tables[0x600 + ((low >> 8) & 0xFF)] ^ tables[0x500 + ((low >> 16) & 0xFF)] ^ tables[0x400 + (low >> 24)]
                    ^ tables[0x300 + data[at + 4]] ^ tables[0x200 + data[at + 5]] ^ tables[0x100 + data[at + 6]] ^ tables[data[at + 7]];
            }
            for (; at < data.Length; at++)
            {
                crc = (crc >> 8) ^ tables[(crc ^ data[at]) & 0xFF];
            }
            return crc;
        }

        public static uint Append(uint crc, ReadOnlySpan<byte> data) => ~Raw(~crc, data);

        /// <summary>
        /// What to XOR into a checksum when bytes change: <paramref name="difference"/> is old XOR new, and
        /// <paramref name="bytesAfter"/> bytes of data follow it.
        /// </summary>
        public static uint Change(ReadOnlySpan<byte> difference, long bytesAfter)
        {
            uint crc = Raw(0, difference);
            for (int index = 0; bytesAfter != 0 && crc != 0; index++, bytesAfter >>= 1)
            {
                if ((bytesAfter & 1) != 0)
                {
                    crc = Multiply(ZeroBytePowers[index], crc);
                }
            }
            return crc;
        }
    }
}
