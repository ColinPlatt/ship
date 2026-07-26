using Ship.Domain;
using Ship.Geography;

namespace Ship.Simulation
{
    /// <summary>
    /// The authoritative aggregate (PLAN.md section 3). This is a deliberately reduced slice of the
    /// full `WorldState` described there - M0 implements SimClock, EconomyState, VesselStore,
    /// CargoContractStore and TerrainDeltaStore to prove the command pipeline, determinism, and save
    /// round-trip end to end. CampaignState, RegionState, PortState, BerthStore,
    /// ConstructionProjectStore, InventoryStore, RouteStore, ShipyardState and WeatherState follow the
    /// same pattern in later milestones and are intentionally out of scope here. WorldState never
    /// stores a GameObject, Component, ScriptableObject, scene reference, animation state, or
    /// platform path.
    /// </summary>
    public sealed class WorldState
    {
        public SimClock Clock { get; }
        public EconomyState Economy { get; }
        public VesselStore Vessels { get; }
        public CargoContractStore Contracts { get; }
        public TerrainDeltaStore Terrain { get; }
        public DefinitionCatalog Catalog { get; }
        public IBaseElevationSource BaseElevation { get; }

        public WorldState(
            DefinitionCatalog catalog,
            IBaseElevationSource baseElevation,
            Money startingCash,
            SimTick startTick = default)
        {
            Catalog = catalog;
            BaseElevation = baseElevation;
            Clock = new SimClock(startTick);
            Economy = new EconomyState(startingCash);
            Vessels = new VesselStore();
            Contracts = new CargoContractStore();
            Terrain = new TerrainDeltaStore();
        }

        public VesselId AllocateVesselId() => Vessels.AllocateId();
    }
}
