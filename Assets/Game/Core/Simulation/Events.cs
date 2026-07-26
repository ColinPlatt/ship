using Ship.Domain;
using Ship.Geography;

namespace Ship.Simulation
{
    /// <summary>
    /// Domain events published by the command pipeline (PLAN.md section 3:
    /// "... application on a fixed tick -> authoritative state change -> result/domain events ->
    /// presentation and UI read models"). Presentation code reacts to these; it never reaches into
    /// authoritative state directly.
    /// </summary>
    public abstract record DomainEvent(SimTick Tick);

    public sealed record ContractAcceptedEvent(SimTick Tick, ContractId Contract) : DomainEvent(Tick);

    public sealed record VesselOrderedEvent(SimTick Tick, VesselId Vessel, DefinitionId ShipClass, Money Cost) : DomainEvent(Tick);

    public sealed record EarthworksCommittedEvent(SimTick Tick, TileAddress Tile, int CellX, int CellY, short DeltaCm, Money Cost, int NewTileRevision) : DomainEvent(Tick);
}
