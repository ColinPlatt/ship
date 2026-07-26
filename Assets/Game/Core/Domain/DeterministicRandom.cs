using System;

namespace Ship.Domain
{
    /// <summary>
    /// A deterministic, portable pseudo-random source (SplitMix64) used everywhere the simulation
    /// needs randomness. <see cref="System.Random"/> is deliberately never used for authoritative
    /// decisions: its algorithm is not a documented cross-version/cross-platform contract, and Unity's
    /// Mono/IL2CPP runtimes are not guaranteed to reproduce the exact same sequence as the plain .NET
    /// runtime these tests run under. SplitMix64 is a small, fully specified, pure-integer algorithm
    /// with no platform-dependent behaviour, so the same seed always produces the same sequence
    /// everywhere.
    /// </summary>
    public struct DeterministicRandom
    {
        private ulong _state;

        public DeterministicRandom(ulong seed)
        {
            _state = seed;
        }

        public ulong NextUInt64()
        {
            unchecked
            {
                _state += 0x9E3779B97F4A7C15UL;
                ulong z = _state;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }

        /// <summary>Unbiased integer in [minInclusive, maxExclusive) via rejection sampling.</summary>
        public int NextInt(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive)
            {
                throw new ArgumentOutOfRangeException(nameof(maxExclusive), "maxExclusive must be greater than minInclusive.");
            }

            ulong range = (ulong)((long)maxExclusive - minInclusive);
            ulong limit = ulong.MaxValue - (ulong.MaxValue % range);
            ulong sample;
            do
            {
                sample = NextUInt64();
            } while (sample >= limit);

            return minInclusive + (int)(sample % range);
        }

        public bool NextBool() => (NextUInt64() & 1) == 1;
    }

    /// <summary>
    /// Named seeded RNG streams (PLAN.md section 3: "Random systems use named seeded streams and
    /// stable iteration order"). Each named stream (e.g. "weather", "sediment", "contract-generation")
    /// is derived independently from the campaign seed so that adding, removing, or reordering draws
    /// from one stream never perturbs any other stream's sequence.
    /// </summary>
    public static class RandomStreams
    {
        public static DeterministicRandom Create(ulong campaignSeed, string streamName)
        {
            ulong streamSeed = Fnv1a64.Combine(Fnv1a64.Combine(Fnv1a64.OffsetBasis, campaignSeed), streamName);
            return new DeterministicRandom(streamSeed);
        }
    }
}
