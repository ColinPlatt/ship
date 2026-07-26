using Ship.CoreTests.Framework;
using Ship.Domain;
using Ship.Simulation;

namespace Ship.CoreTests.Tests
{
    public sealed class CommandPipelineTests
    {
        [Fact]
        public void OrderVessel_Succeeds_DeductsCash_AddsVessel_EmitsEvent()
        {
            var state = TestFixtures.BuildWorld(Money.FromMinorUnits(1_000_000));
            var vesselId = state.AllocateVesselId();

            var result = CommandPipeline.Apply(new OrderVesselCommand(vesselId, TestFixtures.ShipClassId), state);

            Assert.True(result.Success);
            Assert.Equal(1, result.Events.Count);
            Assert.Equal(500_000L, state.Economy.Cash.MinorUnits);
            Assert.True(state.Vessels.Contains(vesselId));
        }

        [Fact]
        public void OrderVessel_InsufficientCash_FailsWithoutMutatingState()
        {
            var state = TestFixtures.BuildWorld(Money.FromMinorUnits(100));
            var vesselId = state.AllocateVesselId();

            var result = CommandPipeline.Apply(new OrderVesselCommand(vesselId, TestFixtures.ShipClassId), state);

            Assert.False(result.Success);
            Assert.True(result.FailureReason!.Contains("Insufficient cash"));
            Assert.Equal(100L, state.Economy.Cash.MinorUnits);
            Assert.False(state.Vessels.Contains(vesselId));
        }

        [Fact]
        public void OrderVessel_UnknownShipClass_Fails()
        {
            var state = TestFixtures.BuildWorld();
            var result = CommandPipeline.Apply(new OrderVesselCommand(state.AllocateVesselId(), new DefinitionId(999_999)), state);
            Assert.False(result.Success);
            Assert.True(result.FailureReason!.Contains("No ship class definition"));
        }

        [Fact]
        public void OrderVessel_DuplicateVesselId_Fails()
        {
            var state = TestFixtures.BuildWorld();
            var vesselId = state.AllocateVesselId();
            var first = CommandPipeline.Apply(new OrderVesselCommand(vesselId, TestFixtures.ShipClassId), state);
            Assert.True(first.Success);

            var second = CommandPipeline.Apply(new OrderVesselCommand(vesselId, TestFixtures.ShipClassId), state);
            Assert.False(second.Success);
            Assert.True(second.FailureReason!.Contains("already exists"));
        }

        [Fact]
        public void AcceptContract_Succeeds_ThenRejectsSecondAcceptance()
        {
            var state = TestFixtures.BuildWorld();

            var first = CommandPipeline.Apply(new AcceptContractCommand(TestFixtures.ContractDefId), state);
            Assert.True(first.Success);
            Assert.Equal(1, state.Contracts.Count);

            var second = CommandPipeline.Apply(new AcceptContractCommand(TestFixtures.ContractDefId), state);
            Assert.False(second.Success);
            Assert.True(second.FailureReason!.Contains("already been accepted"));
            Assert.Equal(1, state.Contracts.Count);
        }

        [Fact]
        public void AcceptContract_UnknownDefinition_Fails()
        {
            var state = TestFixtures.BuildWorld();
            var result = CommandPipeline.Apply(new AcceptContractCommand(new DefinitionId(424242)), state);
            Assert.False(result.Success);
            Assert.True(result.FailureReason!.Contains("No contract definition"));
        }

        [Fact]
        public void CommitEarthworks_Succeeds_DeductsCash_AppliesDelta_UpdatesElevation()
        {
            var state = TestFixtures.BuildWorld(Money.FromMinorUnits(50_000));
            var before = state.Terrain.GetElevation(state.BaseElevation, TestFixtures.SampleTile, 12, 12);

            var result = CommandPipeline.Apply(
                new CommitEarthworksCommand(TestFixtures.SampleTile, 12, 12, -100, Money.FromMinorUnits(10_000)),
                state);

            Assert.True(result.Success);
            Assert.Equal(40_000L, state.Economy.Cash.MinorUnits);

            var after = state.Terrain.GetElevation(state.BaseElevation, TestFixtures.SampleTile, 12, 12);
            Assert.Equal(before.Centimetres - 100, after.Centimetres);
        }

        [Fact]
        public void CommitEarthworks_OutOfBoundsCell_Fails()
        {
            var state = TestFixtures.BuildWorld();
            var result = CommandPipeline.Apply(
                new CommitEarthworksCommand(TestFixtures.SampleTile, 300, 0, 10, Money.Zero),
                state);
            Assert.False(result.Success);
            Assert.True(result.FailureReason!.Contains("out of bounds"));
        }

        [Fact]
        public void CommitEarthworks_NegativeCost_Fails()
        {
            var state = TestFixtures.BuildWorld();
            var result = CommandPipeline.Apply(
                new CommitEarthworksCommand(TestFixtures.SampleTile, 1, 1, 10, Money.FromMinorUnits(-1)),
                state);
            Assert.False(result.Success);
            Assert.True(result.FailureReason!.Contains("negative"));
        }

        [Fact]
        public void CommitEarthworks_InsufficientCash_FailsWithoutMutatingTerrain()
        {
            var state = TestFixtures.BuildWorld(Money.FromMinorUnits(5));
            int revisionBefore = state.Terrain.GetTileRevision(TestFixtures.SampleTile);

            var result = CommandPipeline.Apply(
                new CommitEarthworksCommand(TestFixtures.SampleTile, 1, 1, 10, Money.FromMinorUnits(10_000)),
                state);

            Assert.False(result.Success);
            Assert.Equal(revisionBefore, state.Terrain.GetTileRevision(TestFixtures.SampleTile));
        }

        [Fact]
        public void Validate_DoesNotMutateState()
        {
            var state = TestFixtures.BuildWorld();
            var cashBefore = state.Economy.Cash;

            var validation = CommandPipeline.Validate(new OrderVesselCommand(state.AllocateVesselId(), TestFixtures.ShipClassId), state);

            Assert.True(validation.IsValid);
            Assert.Equal(cashBefore, state.Economy.Cash);
            Assert.Equal(0, state.Vessels.Count);
        }
    }
}
