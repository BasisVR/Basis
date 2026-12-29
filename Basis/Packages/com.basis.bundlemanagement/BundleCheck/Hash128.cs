using System;
using System.Buffers.Binary;

namespace Basis.BundleCheck
{
    /// <summary>Sixteen bytes in file order.</summary>
    public readonly struct Hash128 : IEquatable<Hash128>
    {
        private readonly ulong first, second;

        public Hash128(ReadOnlySpan<byte> bytes)
        {
            first = BinaryPrimitives.ReadUInt64LittleEndian(bytes);
            second = BinaryPrimitives.ReadUInt64LittleEndian(bytes.Slice(8));
        }

        public Hash128(ulong first, ulong second)
        {
            this.first = first;
            this.second = second;
        }

        public void CopyTo(Span<byte> bytes)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(bytes, first);
            BinaryPrimitives.WriteUInt64LittleEndian(bytes.Slice(8), second);
        }

        public bool IsZero => (first | second) == 0;
        public bool Equals(Hash128 other) => first == other.first && second == other.second;
        public override bool Equals(object other) => other is Hash128 hash && Equals(hash);
        public override int GetHashCode() => (first ^ (second * 31)).GetHashCode();
        public static bool operator ==(Hash128 left, Hash128 right) => left.Equals(right);
        public static bool operator !=(Hash128 left, Hash128 right) => !left.Equals(right);
    }
}
