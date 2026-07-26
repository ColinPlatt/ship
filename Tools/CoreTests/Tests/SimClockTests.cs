using System;
using System.Collections.Generic;
using Ship.CoreTests.Framework;
using Ship.Simulation;

namespace Ship.CoreTests.Tests
{
    public sealed class SimClockTests
    {
        [Fact]
        public void AdvanceTicks_MovesCounterByExactAmount()
        {
            var clock = new SimClock();
            clock.AdvanceTicks(37, null);
            Assert.Equal(37L, clock.CurrentTick.Value);
        }

        [Fact]
        public void AdvanceTicks_Negative_Throws()
        {
            var clock = new SimClock();
            Assert.Throws<ArgumentOutOfRangeException>(() => clock.AdvanceTicks(-1, null));
        }

        [Fact]
        public void CadenceFor_FiresLocalEveryFourTicks()
        {
            Assert.True(SimClock.CadenceFor(4).HasFlag(CadenceFlags.Local));
            Assert.True(SimClock.CadenceFor(8).HasFlag(CadenceFlags.Local));
            Assert.False(SimClock.CadenceFor(3).HasFlag(CadenceFlags.Local));
        }

        [Fact]
        public void CadenceFor_FiresOperationalOncePerSimMinute()
        {
            Assert.True(SimClock.CadenceFor(SimClock.OperationalCadenceTicks).HasFlag(CadenceFlags.Operational));
            Assert.False(SimClock.CadenceFor(SimClock.OperationalCadenceTicks - 1).HasFlag(CadenceFlags.Operational));
        }

        [Fact]
        public void CadenceFor_FiresStrategicOncePerSimDay()
        {
            Assert.True(SimClock.CadenceFor(SimClock.StrategicCadenceTicks).HasFlag(CadenceFlags.Strategic));
            Assert.False(SimClock.CadenceFor(SimClock.StrategicCadenceTicks - 1).HasFlag(CadenceFlags.Strategic));
        }

        [Fact]
        public void AdvancingOneAtATime_Vs_OneBigBatch_VisitsIdenticalTicksAndCadences()
        {
            var clockA = new SimClock();
            var clockB = new SimClock();
            var visitedA = new List<(long, CadenceFlags)>();
            var visitedB = new List<(long, CadenceFlags)>();

            for (int i = 0; i < 500; i++)
            {
                clockA.AdvanceTicks(1, (t, f) => visitedA.Add((t.Value, f)));
            }
            clockB.AdvanceTicks(500, (t, f) => visitedB.Add((t.Value, f)));

            Assert.Equal(visitedA.Count, visitedB.Count);
            for (int i = 0; i < visitedA.Count; i++)
            {
                Assert.Equal(visitedA[i], visitedB[i]);
            }
        }
    }
}
