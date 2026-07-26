using System;
using System.Collections.Generic;
using System.Linq;

namespace Ship.Domain
{
    /// <summary>
    /// Base for every immutable authoring definition. ScriptableObjects are authoring assets only
    /// (PLAN.md section 3); at startup they are converted into these immutable records and sealed
    /// inside a <see cref="DefinitionCatalog"/>. Definitions never mutate after the catalog is built.
    /// </summary>
    public abstract record DefinitionBase(DefinitionId Id, string Code, int ContentVersion)
    {
        /// <summary>Stable content hash of this single definition's fields, used to build the
        /// catalog-wide content-version hash and to detect a save referencing a changed definition.</summary>
        public abstract ulong ComputeContentHash();

        protected ulong HashHeader()
        {
            ulong h = Fnv1a64.OffsetBasis;
            h = Fnv1a64.Combine(h, Id.Value);
            h = Fnv1a64.Combine(h, Code);
            h = Fnv1a64.Combine(h, ContentVersion);
            return h;
        }
    }

    /// <summary>Immutable definition for one mechanical ship archetype/class.</summary>
    public sealed record ShipClassDefinition(
        DefinitionId Id,
        string Code,
        int ContentVersion,
        Mass DisplacementMass,
        Volume CargoCapacity,
        Money PurchaseCost) : DefinitionBase(Id, Code, ContentVersion)
    {
        public override ulong ComputeContentHash()
        {
            ulong h = HashHeader();
            h = Fnv1a64.Combine(h, DisplacementMass.Kilograms);
            h = Fnv1a64.Combine(h, CargoCapacity.Litres);
            h = Fnv1a64.Combine(h, PurchaseCost.MinorUnits);
            return h;
        }
    }

    /// <summary>Immutable definition for an offered cargo contract template.</summary>
    public sealed record ContractDefinition(
        DefinitionId Id,
        string Code,
        int ContentVersion,
        Money PayoutAmount,
        Mass CargoMass) : DefinitionBase(Id, Code, ContentVersion)
    {
        public override ulong ComputeContentHash()
        {
            ulong h = HashHeader();
            h = Fnv1a64.Combine(h, PayoutAmount.MinorUnits);
            h = Fnv1a64.Combine(h, CargoMass.Kilograms);
            return h;
        }
    }

    /// <summary>
    /// Immutable, validated collection of every definition available to a running campaign, built
    /// once at startup from authoring assets. Carries a single content-version hash covering every
    /// definition so a save can be rejected up front if the definitions it references have since
    /// changed shape (PLAN.md section 3: "Missing or incompatible definitions fail validation before
    /// a save is loaded").
    /// </summary>
    public sealed class DefinitionCatalog
    {
        private readonly Dictionary<DefinitionId, DefinitionBase> _definitions;

        public ulong ContentVersionHash { get; }

        public DefinitionCatalog(IEnumerable<DefinitionBase> definitions)
        {
            if (definitions is null)
            {
                throw new ArgumentNullException(nameof(definitions));
            }

            _definitions = new Dictionary<DefinitionId, DefinitionBase>();
            foreach (var def in definitions)
            {
                if (!def.Id.IsValid)
                {
                    throw new ArgumentException($"Definition '{def.Code}' has an invalid (zero) DefinitionId.");
                }
                if (!_definitions.TryAdd(def.Id, def))
                {
                    throw new ArgumentException($"Duplicate DefinitionId {def.Id} in catalog (existing: {_definitions[def.Id].Code}, new: {def.Code}).");
                }
            }

            // Content-version hash is order-independent: sort by id before folding so catalog
            // construction order never changes the resulting hash.
            ulong hash = Fnv1a64.OffsetBasis;
            foreach (var def in _definitions.Values.OrderBy(d => d.Id.Value))
            {
                hash = Fnv1a64.Combine(hash, def.Id.Value);
                hash = Fnv1a64.Combine(hash, def.ComputeContentHash());
            }
            ContentVersionHash = hash;
        }

        public bool TryGet<TDefinition>(DefinitionId id, out TDefinition definition) where TDefinition : DefinitionBase
        {
            if (_definitions.TryGetValue(id, out var found) && found is TDefinition typed)
            {
                definition = typed;
                return true;
            }
            definition = null!;
            return false;
        }

        public bool Contains(DefinitionId id) => _definitions.ContainsKey(id);

        public int Count => _definitions.Count;
    }
}
