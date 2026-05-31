using System;
using System.Runtime.InteropServices;

namespace Fox
{
    [Serializable, StructLayout(LayoutKind.Explicit, Size = 8)]
    public struct StrCode : IEquatable<ulong>, IComparable<StrCode>
    {
        [FieldOffset(0)] private ulong hash;
        
        public static readonly StrCode Empty = new StrCode("");

        public StrCode(ReadOnlySpan<char> str)
        {
            hash = Hashing.StringId(str);
        }

        internal StrCode(ulong hash)
        {
            this.hash = hash;
        }

        public bool IsValid() => hash != 0;

        internal ulong Backing => hash;

        // Fox.StrCode
        public static bool operator ==(StrCode a, StrCode b) => a.hash == b.hash;

        public static bool operator !=(StrCode a, StrCode b) => !(a == b);
        
        // string
        public static bool operator ==(StrCode a, string b) => a == new StrCode(b);

        public static bool operator !=(StrCode a, string b) => !(a == b);

        // System.UInt64 comparisons
        public static bool operator ==(StrCode a, ulong b) => a.hash == b;

        public static bool operator !=(StrCode a, ulong b) => !(a == b);

        // Generic overrides
        public override bool Equals(object obj) => obj is StrCode rhs && this == rhs;

        public override int GetHashCode() => unchecked((int)hash);

        public bool Equals(ulong other) => hash.Equals(other);

        // // Bitwise operators
        public static ulong operator &(StrCode a, ulong b) => a.hash & b;
        public static uint operator &(StrCode a, uint b) => (uint)(a.hash & b);

        public override string ToString() => $"0x{hash:x16}";

        // Step-down conversion
        public static explicit operator StrCode32(StrCode value) => new((uint)(value.hash & 0xFFFFFFFF));

        // Comparison
        public int CompareTo(StrCode other) => hash.CompareTo(other.hash);
    }
}