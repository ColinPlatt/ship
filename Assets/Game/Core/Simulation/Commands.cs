using Ship.Domain;
using Ship.Geography;

namespace Ship.Simulation
{
    /// <summary>
    /// Marker for an immutable player-mutation command (PLAN.md section 3 command pipeline). Commands
    /// carry no behaviour; <see cref="CommandPipeline"/> is the only thing that interprets them.
    /// Two-to-three representative commands are implemented for M0, spanning the economy, fleet, and
    /// terrain-edit sub-domains: <see cref="AcceptContractCommand"/>, <see cref="OrderVesselCommand"/>,
    /// <see cref="CommitEarthworksCommand"/>.
    /// </summary>
    public interface ICommand
    {
    }

    /// <summary>Accepts the offered <see cref="ContractDefinition"/> identified by
    /// <see cref="ContractDefinitionId"/>. M0 treats each contract template as accept-once; the
    /// resulting <see cref="ContractInstance"/> is identified by a ContractId sharing the same
    /// numeric value as the definition it was accepted from.</summary>
    public readonly record struct AcceptContractCommand(DefinitionId ContractDefinitionId) : ICommand;

    /// <summary>The caller supplies <see cref="NewVesselId"/> (allocated deterministically by
    /// <see cref="WorldState.AllocateVesselId"/>) rather than the pipeline generating one internally,
    /// so id allocation is itself part of the deterministic, replayable command stream.</summary>
    public readonly record struct OrderVesselCommand(VesselId NewVesselId, DefinitionId ShipClass) : ICommand;

    public readonly record struct CommitEarthworksCommand(TileAddress Tile, int CellX, int CellY, short DeltaCm, Money Cost) : ICommand;

    public readonly struct ValidationResult
    {
        public bool IsValid { get; }
        public string? FailureReason { get; }

        private ValidationResult(bool isValid, string? failureReason)
        {
            IsValid = isValid;
            FailureReason = failureReason;
        }

        public static readonly ValidationResult Valid = new(true, null);
        public static ValidationResult Invalid(string reason) => new(false, reason);
    }

    public readonly struct CommandResult
    {
        public bool Success { get; }
        public string? FailureReason { get; }
        public System.Collections.Generic.IReadOnlyList<DomainEvent> Events { get; }

        private CommandResult(bool success, string? failureReason, System.Collections.Generic.IReadOnlyList<DomainEvent> events)
        {
            Success = success;
            FailureReason = failureReason;
            Events = events;
        }

        private static readonly DomainEvent[] NoEvents = System.Array.Empty<DomainEvent>();

        public static CommandResult Failed(string reason) => new(false, reason, NoEvents);
        public static CommandResult Succeeded(System.Collections.Generic.IReadOnlyList<DomainEvent> events) => new(true, null, events);
    }
}
