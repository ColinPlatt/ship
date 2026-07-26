using Ship.CoreTests.Framework;
using Ship.Domain;
using Ship.Simulation;

namespace Ship.CoreTests.Tests
{
    /// <summary>
    /// The mandatory fixed-clock determinism test: the same seed/definitions and the same command
    /// sequence, applied at the same absolute tick numbers, must produce an identical canonical state
    /// hash regardless of how the ticks leading up to each command were batched. PLAN.md section 3:
    /// "Pause and speed controls advance scheduled ticks; render frame rate never changes results."
    /// </summary>
    public sealed class DeterminismTests
    {
        [Fact]
        public void SameCommands_DifferentTickBatching_ProduceIdenticalStateHash()
        {
            var stateA = TestFixtures.BuildWorld();
            var stateB = TestFixtures.BuildWorld();

            RunScenario(stateA, advanceOneTickAtATime: true);
            RunScenario(stateB, advanceOneTickAtATime: false);

            string hashA = StateHash.Compute(stateA);
            string hashB = StateHash.Compute(stateB);

            Assert.Equal(hashA, hashB);
        }

        [Fact]
        public void DifferentCommands_ProduceDifferentStateHash()
        {
            var stateA = TestFixtures.BuildWorld();
            var stateB = TestFixtures.BuildWorld();

            stateA.Clock.AdvanceTicks(10, null);
            CommandPipeline.Apply(new OrderVesselCommand(stateA.AllocateVesselId(), TestFixtures.ShipClassId), stateA);

            stateB.Clock.AdvanceTicks(10, null);
            // stateB orders no vessel - divergent history.

            Assert.NotEqual(StateHash.Compute(stateA), StateHash.Compute(stateB));
        }

        [Fact]
        public void ReplayingTheSameWorldTwice_ProducesTheSameHashEachTime()
        {
            var state = TestFixtures.BuildPopulatedWorld();
            string h1 = StateHash.Compute(state);
            string h2 = StateHash.Compute(state);
            Assert.Equal(h1, h2);
        }

        private static void RunScenario(WorldState state, bool advanceOneTickAtATime)
        {
            void AdvanceTo(long targetTick)
            {
                long remaining = targetTick - state.Clock.CurrentTick.Value;
                if (remaining <= 0) return;

                if (advanceOneTickAtATime)
                {
                    for (long i = 0; i < remaining; i++)
                    {
                        state.Clock.AdvanceTicks(1, null);
                    }
                }
                else
                {
                    state.Clock.AdvanceTicks(remaining, null);
                }
            }

            AdvanceTo(40);
            var vesselId = state.AllocateVesselId();
            var r1 = CommandPipeline.Apply(new OrderVesselCommand(vesselId, TestFixtures.ShipClassId), state);
            Assert.True(r1.Success, r1.FailureReason ?? "OrderVesselCommand should succeed");

            AdvanceTo(140);
            var r2 = CommandPipeline.Apply(new AcceptContractCommand(TestFixtures.ContractDefId), state);
            Assert.True(r2.Success, r2.FailureReason ?? "AcceptContractCommand should succeed");

            AdvanceTo(501);
            var r3 = CommandPipeline.Apply(new CommitEarthworksCommand(TestFixtures.SampleTile, 10, 20, -150, Money.FromMinorUnits(20_000)), state);
            Assert.True(r3.Success, r3.FailureReason ?? "CommitEarthworksCommand should succeed");

            AdvanceTo(1000);
        }
    }
}
