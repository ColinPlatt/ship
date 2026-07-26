using System.Collections.Generic;
using System.Linq;
using Ship.Domain;

namespace Ship.Simulation
{
    public sealed record VesselInstance(VesselId Id, DefinitionId ShipClass, SimTick OrderedAtTick);

    /// <summary>Minimal slice of PLAN.md's VesselStore. Deterministic id allocation lives here
    /// (a simple monotonically increasing counter) rather than anything random, so replaying the same
    /// command stream always allocates the same ids in the same order.</summary>
    public sealed class VesselStore
    {
        private readonly Dictionary<VesselId, VesselInstance> _vessels = new();
        private ulong _nextId = 1;

        public VesselId AllocateId() => new(_nextId++);

        public bool Contains(VesselId id) => _vessels.ContainsKey(id);

        public void Add(VesselInstance vessel) => _vessels.Add(vessel.Id, vessel);

        public bool TryGet(VesselId id, out VesselInstance vessel) => _vessels.TryGetValue(id, out vessel!);

        /// <summary>Stable ascending-by-id order, used by StateHash and save serialization.</summary>
        public IEnumerable<VesselInstance> AllOrdered() => _vessels.Values.OrderBy(v => v.Id.Value);

        public int Count => _vessels.Count;
    }
}
