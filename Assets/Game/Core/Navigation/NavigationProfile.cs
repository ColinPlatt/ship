using System;
using Ship.Domain;

namespace Ship.Navigation
{
    /// <summary>
    /// Per-vessel navigation constraints, derived from the vessel definition
    /// (PLAN.md section 6). A profile is immutable and is one component of the
    /// navigation cache key, so two vessels with identical profiles share
    /// cached corridors.
    /// </summary>
    /// <remarks>
    /// Vertical quantities use <see cref="ElevationCm"/> so they compose
    /// directly with bed elevations and tide levels without unit conversion.
    /// Horizontal quantities are plain integer centimetres: ADR-0001 mandates
    /// integer units, and Ship.Domain has no horizontal length type yet. If one
    /// is added, BeamCm/LengthCm/MinChannelWidthCm/TurningRadiusCm should move
    /// to it.
    /// </remarks>
    public readonly record struct NavigationProfile
    {
        /// <summary>Vertical distance from waterline to the lowest point of the hull.</summary>
        public ElevationCm DraughtCm { get; }

        /// <summary>Water that must remain between keel and bed at all times.</summary>
        public ElevationCm UnderKeelClearanceCm { get; }

        /// <summary>Extra effective draught from squat at speed.</summary>
        public ElevationCm SquatAllowanceCm { get; }

        public int BeamCm { get; }
        public int LengthCm { get; }
        public int MinChannelWidthCm { get; }
        public int TurningRadiusCm { get; }

        /// <summary>Vessel may not transit when the tidal window is closed.</summary>
        public bool RequiresTidalWindow { get; }

        /// <summary>Vessel may not transit without tug assignment.</summary>
        public bool RequiresTug { get; }

        public NavigationProfile(
            ElevationCm draughtCm,
            ElevationCm underKeelClearanceCm,
            ElevationCm squatAllowanceCm,
            int beamCm,
            int lengthCm,
            int minChannelWidthCm,
            int turningRadiusCm,
            bool requiresTidalWindow = false,
            bool requiresTug = false)
        {
            if (draughtCm.Centimetres <= 0)
                throw new ArgumentOutOfRangeException(nameof(draughtCm), "Draught must be positive.");
            if (underKeelClearanceCm.Centimetres < 0)
                throw new ArgumentOutOfRangeException(nameof(underKeelClearanceCm), "Under-keel clearance cannot be negative.");
            if (squatAllowanceCm.Centimetres < 0)
                throw new ArgumentOutOfRangeException(nameof(squatAllowanceCm), "Squat allowance cannot be negative.");
            if (beamCm <= 0) throw new ArgumentOutOfRangeException(nameof(beamCm));
            if (lengthCm <= 0) throw new ArgumentOutOfRangeException(nameof(lengthCm));
            if (minChannelWidthCm < beamCm)
                throw new ArgumentOutOfRangeException(nameof(minChannelWidthCm),
                    "Minimum channel width cannot be narrower than the vessel's beam.");
            if (turningRadiusCm <= 0) throw new ArgumentOutOfRangeException(nameof(turningRadiusCm));

            DraughtCm = draughtCm;
            UnderKeelClearanceCm = underKeelClearanceCm;
            SquatAllowanceCm = squatAllowanceCm;
            BeamCm = beamCm;
            LengthCm = lengthCm;
            MinChannelWidthCm = minChannelWidthCm;
            TurningRadiusCm = turningRadiusCm;
            RequiresTidalWindow = requiresTidalWindow;
            RequiresTug = requiresTug;
        }

        /// <summary>
        /// Water depth this vessel needs beneath the surface in order to transit:
        /// <c>safeDepth = draught + underKeelClearance + squatAllowance</c>
        /// (PLAN.md section 6). Checked arithmetic per ADR-0001; the operands are
        /// vessel dimensions, so overflow indicates a malformed definition.
        /// </summary>
        public ElevationCm SafeDepthCm => DraughtCm + UnderKeelClearanceCm + SquatAllowanceCm;

        /// <summary>
        /// Water available above the bed at a given tide level:
        /// <c>availableDepth = tideWaterLevel - currentBedElevation</c>
        /// (PLAN.md section 6). Negative when the bed is above the waterline,
        /// i.e. dry land.
        /// </summary>
        public static ElevationCm AvailableDepth(ElevationCm tideWaterLevelCm, ElevationCm bedElevationCm)
            => tideWaterLevelCm - bedElevationCm;

        /// <summary>True when a cell's water column clears this vessel's safe depth.</summary>
        public bool HasSufficientDepth(ElevationCm tideWaterLevelCm, ElevationCm bedElevationCm)
            => AvailableDepth(tideWaterLevelCm, bedElevationCm) >= SafeDepthCm;
    }
}
