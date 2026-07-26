using System;
using System.Collections.Generic;
using Ship.Domain;

namespace Ship.Simulation
{
    /// <summary>
    /// The command pipeline shape from PLAN.md section 3:
    /// <code>
    /// immutable command -> validation and preview -> application on a fixed tick
    ///   -> authoritative state change -> result/domain events
    /// </code>
    /// <see cref="Validate"/> never mutates state (it is what the UI calls for preview/affordance
    /// checks). <see cref="Apply"/> re-validates before mutating, so a command can never partially
    /// apply: either every mutation for a command happens, or none do.
    /// </summary>
    public static class CommandPipeline
    {
        public static ValidationResult Validate(ICommand command, WorldState state)
        {
            return command switch
            {
                AcceptContractCommand c => ValidateAcceptContract(c, state),
                OrderVesselCommand c => ValidateOrderVessel(c, state),
                CommitEarthworksCommand c => ValidateCommitEarthworks(c, state),
                _ => ValidationResult.Invalid($"Unknown command type '{command.GetType().Name}'."),
            };
        }

        public static CommandResult Apply(ICommand command, WorldState state)
        {
            var validation = Validate(command, state);
            if (!validation.IsValid)
            {
                return CommandResult.Failed(validation.FailureReason!);
            }

            var tick = state.Clock.CurrentTick;

            switch (command)
            {
                case AcceptContractCommand c:
                {
                    var contractId = new ContractId(c.ContractDefinitionId.Value);
                    state.Contracts.Add(new ContractInstance(contractId, tick));
                    return CommandResult.Succeeded(new DomainEvent[] { new ContractAcceptedEvent(tick, contractId) });
                }
                case OrderVesselCommand c:
                {
                    state.Catalog.TryGet<ShipClassDefinition>(c.ShipClass, out var def);
                    state.Economy.Debit(def.PurchaseCost);
                    state.Vessels.Add(new VesselInstance(c.NewVesselId, c.ShipClass, tick));
                    return CommandResult.Succeeded(new DomainEvent[] { new VesselOrderedEvent(tick, c.NewVesselId, c.ShipClass, def.PurchaseCost) });
                }
                case CommitEarthworksCommand c:
                {
                    state.Economy.Debit(c.Cost);
                    int newRevision = state.Terrain.ApplyDelta(Geography.TerrainDeltaLayer.Earthworks, c.Tile, c.CellX, c.CellY, c.DeltaCm);
                    return CommandResult.Succeeded(new DomainEvent[] { new EarthworksCommittedEvent(tick, c.Tile, c.CellX, c.CellY, c.DeltaCm, c.Cost, newRevision) });
                }
                default:
                    return CommandResult.Failed($"Unknown command type '{command.GetType().Name}'.");
            }
        }

        private static ValidationResult ValidateAcceptContract(AcceptContractCommand c, WorldState state)
        {
            if (!c.ContractDefinitionId.IsValid)
            {
                return ValidationResult.Invalid("Contract definition id is empty.");
            }
            if (!state.Catalog.TryGet<ContractDefinition>(c.ContractDefinitionId, out _))
            {
                return ValidationResult.Invalid($"No contract definition found for {c.ContractDefinitionId}.");
            }
            var contractId = new ContractId(c.ContractDefinitionId.Value);
            if (state.Contracts.IsAccepted(contractId))
            {
                return ValidationResult.Invalid($"Contract for {c.ContractDefinitionId} has already been accepted.");
            }
            return ValidationResult.Valid;
        }

        private static ValidationResult ValidateOrderVessel(OrderVesselCommand c, WorldState state)
        {
            if (!c.NewVesselId.IsValid)
            {
                return ValidationResult.Invalid("New vessel id is empty.");
            }
            if (state.Vessels.Contains(c.NewVesselId))
            {
                return ValidationResult.Invalid($"{c.NewVesselId} already exists.");
            }
            if (!state.Catalog.TryGet<ShipClassDefinition>(c.ShipClass, out var def))
            {
                return ValidationResult.Invalid($"No ship class definition found for {c.ShipClass}.");
            }
            if (state.Economy.Cash < def.PurchaseCost)
            {
                return ValidationResult.Invalid($"Insufficient cash: have {state.Economy.Cash}, need {def.PurchaseCost}.");
            }
            return ValidationResult.Valid;
        }

        private static ValidationResult ValidateCommitEarthworks(CommitEarthworksCommand c, WorldState state)
        {
            if (c.CellX < 0 || c.CellX >= Geography.TerrainDeltaStore.TileSize || c.CellY < 0 || c.CellY >= Geography.TerrainDeltaStore.TileSize)
            {
                return ValidationResult.Invalid($"Cell ({c.CellX},{c.CellY}) is out of bounds for a {Geography.TerrainDeltaStore.TileSize}x{Geography.TerrainDeltaStore.TileSize} tile.");
            }
            if (c.Cost < Money.Zero)
            {
                return ValidationResult.Invalid("Earthworks cost cannot be negative.");
            }
            if (state.Economy.Cash < c.Cost)
            {
                return ValidationResult.Invalid($"Insufficient cash: have {state.Economy.Cash}, need {c.Cost}.");
            }
            return ValidationResult.Valid;
        }
    }
}
