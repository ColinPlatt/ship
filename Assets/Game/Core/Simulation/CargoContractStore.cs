using System.Collections.Generic;
using System.Linq;
using Ship.Domain;

namespace Ship.Simulation
{
    public sealed record ContractInstance(ContractId Id, SimTick AcceptedAtTick);

    /// <summary>Minimal slice of PLAN.md's CargoContractStore: which contracts the player has
    /// accepted. Contract templates themselves live in the DefinitionCatalog.</summary>
    public sealed class CargoContractStore
    {
        private readonly Dictionary<ContractId, ContractInstance> _accepted = new();

        public bool IsAccepted(ContractId id) => _accepted.ContainsKey(id);

        public void Add(ContractInstance instance) => _accepted.Add(instance.Id, instance);

        public IEnumerable<ContractInstance> AllOrdered() => _accepted.Values.OrderBy(c => c.Id.Value);

        public int Count => _accepted.Count;
    }
}
