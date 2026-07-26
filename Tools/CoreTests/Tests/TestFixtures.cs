using Ship.CoreTests.Framework;
using Ship.Domain;
using Ship.Geography;
using Ship.Persistence;
using Ship.Simulation;

namespace Ship.CoreTests.Tests
{
    /// <summary>Shared building blocks for tests: a small definition catalog with one ship class and
    /// one contract template, plus helpers to build worlds and compare persistence DTOs.</summary>
    internal static class TestFixtures
    {
        public static readonly DefinitionId ShipClassId = new(100);
        public static readonly DefinitionId ContractDefId = new(200);

        public static DefinitionCatalog BuildCatalog()
        {
            return new DefinitionCatalog(new DefinitionBase[]
            {
                new ShipClassDefinition(ShipClassId, "coastal-steamer", ContentVersion: 1,
                    DisplacementMass: new Mass(1200), CargoCapacity: new Volume(50_000), PurchaseCost: Money.FromMinorUnits(500_000)),
                new ContractDefinition(ContractDefId, "coal-contract-1", ContentVersion: 1,
                    PayoutAmount: Money.FromMinorUnits(75_000), CargoMass: new Mass(800)),
            });
        }

        public static IBaseElevationSource BuildBaseElevation() => new InMemoryBaseElevationSource(flatElevationCm: -300);

        public static WorldState BuildWorld(Money? startingCash = null)
        {
            return new WorldState(BuildCatalog(), BuildBaseElevation(), startingCash ?? Money.FromMinorUnits(1_000_000));
        }

        public static readonly TileAddress SampleTile = new(DatasetVersion: 1, RegionId: 7, Lod: 0, X: 3, Y: 4);

        /// <summary>Builds a world and applies one of each representative command, so persistence
        /// and determinism tests exercise every store.</summary>
        public static WorldState BuildPopulatedWorld()
        {
            var world = BuildWorld();
            world.Clock.AdvanceTicks(40, null);

            var vesselId = world.AllocateVesselId();
            var r1 = CommandPipeline.Apply(new OrderVesselCommand(vesselId, ShipClassId), world);
            Assert.True(r1.Success, r1.FailureReason ?? "seed OrderVesselCommand should succeed");

            var r2 = CommandPipeline.Apply(new AcceptContractCommand(ContractDefId), world);
            Assert.True(r2.Success, r2.FailureReason ?? "seed AcceptContractCommand should succeed");

            var r3 = CommandPipeline.Apply(new CommitEarthworksCommand(SampleTile, 10, 20, DeltaCm: -150, Money.FromMinorUnits(20_000)), world);
            Assert.True(r3.Success, r3.FailureReason ?? "seed CommitEarthworksCommand should succeed");

            world.Clock.AdvanceTicks(10, null);
            return world;
        }

        public static void AssertDtoEqual(WorldStateDto expected, WorldStateDto actual)
        {
            Assert.Equal(expected.CurrentTick, actual.CurrentTick);
            Assert.Equal(expected.CashMinorUnits, actual.CashMinorUnits);
            Assert.Equal(expected.Vessels.Length, actual.Vessels.Length);
            for (int i = 0; i < expected.Vessels.Length; i++)
            {
                Assert.Equal(expected.Vessels[i].Id, actual.Vessels[i].Id);
                Assert.Equal(expected.Vessels[i].ShipClassDefinitionId, actual.Vessels[i].ShipClassDefinitionId);
                Assert.Equal(expected.Vessels[i].OrderedAtTick, actual.Vessels[i].OrderedAtTick);
            }
            Assert.Equal(expected.Contracts.Length, actual.Contracts.Length);
            for (int i = 0; i < expected.Contracts.Length; i++)
            {
                Assert.Equal(expected.Contracts[i].Id, actual.Contracts[i].Id);
                Assert.Equal(expected.Contracts[i].AcceptedAtTick, actual.Contracts[i].AcceptedAtTick);
            }
            Assert.Equal(expected.TerrainBlocks.Length, actual.TerrainBlocks.Length);
            for (int i = 0; i < expected.TerrainBlocks.Length; i++)
            {
                var e = expected.TerrainBlocks[i];
                var a = actual.TerrainBlocks[i];
                Assert.Equal(e.Layer, a.Layer);
                Assert.Equal(e.DatasetVersion, a.DatasetVersion);
                Assert.Equal(e.RegionId, a.RegionId);
                Assert.Equal(e.Lod, a.Lod);
                Assert.Equal(e.X, a.X);
                Assert.Equal(e.Y, a.Y);
                Assert.Equal(e.BlockX, a.BlockX);
                Assert.Equal(e.BlockY, a.BlockY);
                Assert.Equal(e.Revision, a.Revision);
                Assert.SequenceEqual(e.Cells, a.Cells);
            }
        }

        public static string TempSavePath(string label)
            => System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"ship-test-{label}-{System.Guid.NewGuid():N}.ship");
    }
}
