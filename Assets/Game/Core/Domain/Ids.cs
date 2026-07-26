using System;

namespace Ship.Domain
{
    // Stable, strongly-typed identifiers. Every saveable/referenceable "thing" in the authoritative
    // simulation is addressed by one of these, never by a raw int/long/string, so the compiler
    // prevents a VesselId from being handed to something that expects a BerthId, and so the shape
    // of an identifier can evolve (e.g. from ulong to a struct with extra bits) in one place.
    //
    // Value 0 is reserved as "no id" (Empty) for every id type, matching default(TId) so that
    // uninitialised fields in DTOs are unambiguously invalid rather than silently aliasing a real id.

    public readonly record struct VesselId(ulong Value) : IComparable<VesselId>
    {
        public static readonly VesselId Empty = default;
        public bool IsValid => Value != 0;
        public int CompareTo(VesselId other) => Value.CompareTo(other.Value);
        public override string ToString() => $"Vessel#{Value}";
    }

    public readonly record struct BerthId(ulong Value) : IComparable<BerthId>
    {
        public static readonly BerthId Empty = default;
        public bool IsValid => Value != 0;
        public int CompareTo(BerthId other) => Value.CompareTo(other.Value);
        public override string ToString() => $"Berth#{Value}";
    }

    public readonly record struct ContractId(ulong Value) : IComparable<ContractId>
    {
        public static readonly ContractId Empty = default;
        public bool IsValid => Value != 0;
        public int CompareTo(ContractId other) => Value.CompareTo(other.Value);
        public override string ToString() => $"Contract#{Value}";
    }

    /// <summary>
    /// Opaque stable identifier for a terrain tile, referenced from save data, definitions and other
    /// stores. Distinct from <see cref="Ship.Geography.TileAddress"/>, which is the decomposed
    /// (datasetVersion, regionId, lod, x, y) addressing tuple that Geography derives a TileId from.
    /// Domain must not depend on Geography, hence the split.
    /// </summary>
    public readonly record struct TileId(ulong Value) : IComparable<TileId>
    {
        public static readonly TileId Empty = default;
        public bool IsValid => Value != 0;
        public int CompareTo(TileId other) => Value.CompareTo(other.Value);
        public override string ToString() => $"Tile#{Value:X16}";
    }

    /// <summary>
    /// Identifies an immutable content definition (ship class, cargo type, contract template, ...)
    /// inside a <see cref="DefinitionCatalog"/>. Definitions are never mutated at runtime; saved
    /// instances reference a DefinitionId plus the catalog's content-version hash so that a save
    /// referencing a definition that has since changed shape can be rejected before it corrupts
    /// live state.
    /// </summary>
    public readonly record struct DefinitionId(ulong Value) : IComparable<DefinitionId>
    {
        public static readonly DefinitionId Empty = default;
        public bool IsValid => Value != 0;
        public int CompareTo(DefinitionId other) => Value.CompareTo(other.Value);
        public override string ToString() => $"Def#{Value}";
    }
}
