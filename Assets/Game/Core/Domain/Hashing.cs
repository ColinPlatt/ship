using System;

namespace Ship.Domain
{
    /// <summary>
    /// A pure, portable, non-cryptographic 64-bit hash (FNV-1a) used wherever the codebase needs a
    /// stable, deterministic fingerprint that does not depend on the platform's default hash-code
    /// implementation (Object.GetHashCode() is explicitly NOT stable across processes/platforms and
    /// must never be used for authoritative or saved data).
    /// </summary>
    public static class Fnv1a64
    {
        public const ulong OffsetBasis = 14695981039346656037UL;
        private const ulong Prime = 1099511628211UL;

        public static ulong Combine(ulong hash, byte value)
        {
            unchecked
            {
                hash ^= value;
                hash *= Prime;
            }
            return hash;
        }

        public static ulong Combine(ulong hash, long value)
        {
            for (int i = 0; i < 8; i++)
            {
                hash = Combine(hash, (byte)(value >> (i * 8)));
            }
            return hash;
        }

        public static ulong Combine(ulong hash, ulong value)
        {
            for (int i = 0; i < 8; i++)
            {
                hash = Combine(hash, (byte)(value >> (i * 8)));
            }
            return hash;
        }

        public static ulong Combine(ulong hash, int value) => Combine(hash, (long)value);

        public static ulong Combine(ulong hash, string value)
        {
            if (value is null)
            {
                return Combine(hash, (byte)0);
            }

            for (int i = 0; i < value.Length; i++)
            {
                hash = Combine(hash, (byte)(value[i] & 0xFF));
                hash = Combine(hash, (byte)(value[i] >> 8));
            }
            return hash;
        }

        public static ulong ComputeBytes(ReadOnlySpan<byte> bytes)
        {
            ulong hash = OffsetBasis;
            foreach (byte b in bytes)
            {
                hash = Combine(hash, b);
            }
            return hash;
        }
    }
}
