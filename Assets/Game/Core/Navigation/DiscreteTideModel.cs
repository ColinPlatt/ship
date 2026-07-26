using System;
using System.Collections.Generic;
using Ship.Domain;

namespace Ship.Navigation
{
    /// <summary>One step of the repeating tidal cycle.</summary>
    /// <param name="DurationTicks">Length of this band, in sim ticks. Must be positive.</param>
    /// <param name="WaterLevelCm">Water level held for the whole band, in the tile's vertical datum.</param>
    /// <param name="IsTransitWindow">
    /// Whether vessels whose profile sets <see cref="NavigationProfile.RequiresTidalWindow"/>
    /// may transit during this band.
    /// </param>
    public readonly record struct TideBand(long DurationTicks, ElevationCm WaterLevelCm, bool IsTransitWindow);

    /// <summary>
    /// The first tide model called for by PLAN.md section 6: a repeating cycle of
    /// discrete bands, each holding a constant water level. Continuous prediction
    /// and current-assisted routing come later, once the basic depth and clearance
    /// constraints are correct.
    /// </summary>
    /// <remarks>
    /// Level is a pure function of the tick, with no internal mutable state, so it
    /// is safe to query from cached path validation and replays alike. The band
    /// index is deliberately exposed: PLAN.md section 6 makes tide band part of the
    /// navigation cache key, and a band index is stable where a raw level is not.
    /// </remarks>
    public sealed class DiscreteTideModel
    {
        private readonly TideBand[] _bands;
        private readonly long[] _cumulativeEndTicks;

        public long CycleTicks { get; }
        public int BandCount => _bands.Length;

        public DiscreteTideModel(IReadOnlyList<TideBand> bands)
        {
            if (bands is null) throw new ArgumentNullException(nameof(bands));
            if (bands.Count == 0)
                throw new ArgumentException("A tide model needs at least one band.", nameof(bands));

            _bands = new TideBand[bands.Count];
            _cumulativeEndTicks = new long[bands.Count];

            long running = 0;
            for (var i = 0; i < bands.Count; i++)
            {
                var band = bands[i];
                if (band.DurationTicks <= 0)
                    throw new ArgumentOutOfRangeException(nameof(bands),
                        $"Band {i} has non-positive duration {band.DurationTicks}.");
                running = checked(running + band.DurationTicks);
                _bands[i] = band;
                _cumulativeEndTicks[i] = running;
            }

            CycleTicks = running;
        }

        /// <summary>
        /// Index of the band covering <paramref name="tick"/>. Ticks before zero wrap
        /// backwards through the cycle rather than clamping, so a replay that starts at
        /// a negative tick sees the same phase as one that does not.
        /// </summary>
        public int BandIndexAt(SimTick tick)
        {
            var phase = tick.Value % CycleTicks;
            if (phase < 0) phase += CycleTicks;   // C# % is truncated, not floored

            // Bands are few (a handful per cycle); linear scan beats binary search here
            // and keeps the ordering obvious.
            for (var i = 0; i < _cumulativeEndTicks.Length; i++)
            {
                if (phase < _cumulativeEndTicks[i]) return i;
            }
            return _cumulativeEndTicks.Length - 1;  // unreachable: phase < CycleTicks
        }

        public TideBand BandAt(SimTick tick) => _bands[BandIndexAt(tick)];

        /// <summary>Water level in force at <paramref name="tick"/>.</summary>
        public ElevationCm LevelAt(SimTick tick) => BandAt(tick).WaterLevelCm;

        /// <summary>Whether tidal-window-restricted vessels may transit at <paramref name="tick"/>.</summary>
        public bool IsTransitWindowOpen(SimTick tick) => BandAt(tick).IsTransitWindow;

        /// <summary>
        /// First tick at or after <paramref name="from"/> at which the transit window is
        /// open, or null if no band in the cycle is a transit window. Used to answer
        /// "when can this vessel sail?" without stepping the clock.
        /// </summary>
        public SimTick? NextWindowOpening(SimTick from)
        {
            if (IsTransitWindowOpen(from)) return from;

            var anyWindow = false;
            foreach (var band in _bands)
            {
                if (band.IsTransitWindow) { anyWindow = true; break; }
            }
            if (!anyWindow) return null;

            // Walk band boundaries rather than ticks: at most BandCount steps.
            var tick = from;
            for (var step = 0; step < _bands.Length; step++)
            {
                tick = NextBandBoundary(tick);
                if (IsTransitWindowOpen(tick)) return tick;
            }
            return null;
        }

        /// <summary>First tick strictly after <paramref name="tick"/> at which the band changes.</summary>
        public SimTick NextBandBoundary(SimTick tick)
        {
            var phase = tick.Value % CycleTicks;
            if (phase < 0) phase += CycleTicks;

            var index = BandIndexAt(tick);
            var ticksRemaining = _cumulativeEndTicks[index] - phase;
            return tick + ticksRemaining;
        }
    }
}
