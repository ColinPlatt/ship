using System;

namespace Ship.Domain
{
    // Explicit integer unit types (PLAN.md section 3, "Time and determinism"):
    //   "Money, time, mass, volume, inventory, elevation, and design limits use explicit integer
    //    units ... Integer arithmetic only - no float/double in authoritative quantities."
    //
    // Every arithmetic operator below runs inside an explicit `checked` block regardless of the
    // caller's compilation context, so overflow always throws OverflowException instead of wrapping
    // silently. Wrapping authoritative money/mass/time around a 64-bit boundary is exactly the kind
    // of divergence that would break cross-platform determinism, so we fail loudly instead.

    /// <summary>Money in minor units (e.g. cents / pence). Never a float or decimal.</summary>
    public readonly record struct Money : IComparable<Money>
    {
        public long MinorUnits { get; }

        public Money(long minorUnits) => MinorUnits = minorUnits;

        public static readonly Money Zero = new(0);
        public static readonly Money MaxValue = new(long.MaxValue);
        public static readonly Money MinValue = new(long.MinValue);

        public static Money FromMinorUnits(long minorUnits) => new(minorUnits);

        public static Money operator +(Money a, Money b) => checked(new Money(a.MinorUnits + b.MinorUnits));
        public static Money operator -(Money a, Money b) => checked(new Money(a.MinorUnits - b.MinorUnits));
        public static Money operator *(Money a, long scalar) => checked(new Money(a.MinorUnits * scalar));
        public static Money operator -(Money a) => checked(new Money(-a.MinorUnits));

        public static bool operator <(Money a, Money b) => a.MinorUnits < b.MinorUnits;
        public static bool operator >(Money a, Money b) => a.MinorUnits > b.MinorUnits;
        public static bool operator <=(Money a, Money b) => a.MinorUnits <= b.MinorUnits;
        public static bool operator >=(Money a, Money b) => a.MinorUnits >= b.MinorUnits;

        public int CompareTo(Money other) => MinorUnits.CompareTo(other.MinorUnits);
        public override string ToString() => $"{MinorUnits / 100}.{Math.Abs(MinorUnits % 100):D2}";
    }

    /// <summary>Mass in whole kilograms.</summary>
    public readonly record struct Mass : IComparable<Mass>
    {
        public long Kilograms { get; }

        public Mass(long kilograms) => Kilograms = kilograms;

        public static readonly Mass Zero = new(0);

        public static Mass operator +(Mass a, Mass b) => checked(new Mass(a.Kilograms + b.Kilograms));
        public static Mass operator -(Mass a, Mass b) => checked(new Mass(a.Kilograms - b.Kilograms));
        public static Mass operator *(Mass a, long scalar) => checked(new Mass(a.Kilograms * scalar));

        public static bool operator <(Mass a, Mass b) => a.Kilograms < b.Kilograms;
        public static bool operator >(Mass a, Mass b) => a.Kilograms > b.Kilograms;
        public static bool operator <=(Mass a, Mass b) => a.Kilograms <= b.Kilograms;
        public static bool operator >=(Mass a, Mass b) => a.Kilograms >= b.Kilograms;

        public int CompareTo(Mass other) => Kilograms.CompareTo(other.Kilograms);
        public override string ToString() => $"{Kilograms} kg";
    }

    /// <summary>Volume in whole litres (cubic decimetres). Used for cargo and dredge/fill volumes.</summary>
    public readonly record struct Volume : IComparable<Volume>
    {
        public long Litres { get; }

        public Volume(long litres) => Litres = litres;

        public static readonly Volume Zero = new(0);

        public static Volume operator +(Volume a, Volume b) => checked(new Volume(a.Litres + b.Litres));
        public static Volume operator -(Volume a, Volume b) => checked(new Volume(a.Litres - b.Litres));
        public static Volume operator *(Volume a, long scalar) => checked(new Volume(a.Litres * scalar));

        public static bool operator <(Volume a, Volume b) => a.Litres < b.Litres;
        public static bool operator >(Volume a, Volume b) => a.Litres > b.Litres;
        public static bool operator <=(Volume a, Volume b) => a.Litres <= b.Litres;
        public static bool operator >=(Volume a, Volume b) => a.Litres >= b.Litres;

        public int CompareTo(Volume other) => Litres.CompareTo(other.Litres);
        public override string ToString() => $"{Litres} L";
    }

    /// <summary>
    /// Signed elevation in whole centimetres (PLAN.md section 4: "Decode authoritative elevation to
    /// signed integer centimetres"). Used for base elevation and every terrain delta layer.
    /// </summary>
    public readonly record struct ElevationCm : IComparable<ElevationCm>
    {
        public int Centimetres { get; }

        public ElevationCm(int centimetres) => Centimetres = centimetres;

        public static readonly ElevationCm Zero = new(0);

        public static ElevationCm operator +(ElevationCm a, ElevationCm b) => checked(new ElevationCm(a.Centimetres + b.Centimetres));
        public static ElevationCm operator -(ElevationCm a, ElevationCm b) => checked(new ElevationCm(a.Centimetres - b.Centimetres));

        public static bool operator <(ElevationCm a, ElevationCm b) => a.Centimetres < b.Centimetres;
        public static bool operator >(ElevationCm a, ElevationCm b) => a.Centimetres > b.Centimetres;
        public static bool operator <=(ElevationCm a, ElevationCm b) => a.Centimetres <= b.Centimetres;
        public static bool operator >=(ElevationCm a, ElevationCm b) => a.Centimetres >= b.Centimetres;

        public int CompareTo(ElevationCm other) => Centimetres.CompareTo(other.Centimetres);
        public override string ToString() => $"{Centimetres} cm";
    }

    /// <summary>
    /// One tick of the single authoritative integer simulation clock (PLAN.md section 3: "Use one
    /// integer simulation clock and schedule systems from it"). Render frame rate never appears here.
    /// </summary>
    public readonly record struct SimTick : IComparable<SimTick>
    {
        public long Value { get; }

        public SimTick(long value) => Value = value;

        public static readonly SimTick Zero = new(0);

        public static SimTick operator +(SimTick a, long delta) => checked(new SimTick(a.Value + delta));
        public static SimTick operator -(SimTick a, long delta) => checked(new SimTick(a.Value - delta));

        public static bool operator <(SimTick a, SimTick b) => a.Value < b.Value;
        public static bool operator >(SimTick a, SimTick b) => a.Value > b.Value;
        public static bool operator <=(SimTick a, SimTick b) => a.Value <= b.Value;
        public static bool operator >=(SimTick a, SimTick b) => a.Value >= b.Value;

        public int CompareTo(SimTick other) => Value.CompareTo(other.Value);
        public override string ToString() => $"t{Value}";
    }
}
