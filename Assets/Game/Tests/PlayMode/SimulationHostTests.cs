using System;
using System.Collections;
using NUnit.Framework;
using Ship.Domain;
using Ship.Geography;
using Ship.Simulation;
using Ship.Unity.Runtime;
using UnityEngine;
using UnityEngine.TestTools;

namespace Ship.Tests.PlayMode
{
    /// <summary>
    /// Verifies the Unity/simulation seam inside a real player loop.
    /// </summary>
    /// <remarks>
    /// These exist because Tools/CoreTests cannot cover this ground: it never loads
    /// UnityEngine, so it cannot observe what a MonoBehaviour does across real frames.
    /// The property under test is the one PLAN.md section 3 and section 6 both depend
    /// on — simulation time is a function of elapsed time only, never of how that time
    /// was chopped into frames.
    /// </remarks>
    public sealed class SimulationHostTests
    {
        private GameObject _go;

        private static WorldState BuildWorld() => new(
            new DefinitionCatalog(Array.Empty<DefinitionBase>()),
            new InMemoryBaseElevationSource(flatElevationCm: -1_000),
            Money.FromMinorUnits(1_000_000));

        private SimulationHost NewHost(bool boot = true)
        {
            _go = new GameObject("SimulationHost");
            var host = _go.AddComponent<SimulationHost>();
            if (boot) host.Boot(BuildWorld());
            return host;
        }

        [TearDown]
        public void TearDown()
        {
            if (_go != null) UnityEngine.Object.DestroyImmediate(_go);
            _go = null;
        }

        [Test]
        public void Awake_BootsADefaultWorld_SoTheComponentIsUsableStandalone()
        {
            var host = NewHost(boot: false);
            Assert.IsTrue(host.IsBooted, "Awake should have created a default world");
            Assert.IsNotNull(host.World);
            Assert.AreEqual(0, host.TicksAdvanced);
        }

        [Test]
        public void AdvanceBy_ConvertsElapsedTimeToWholeTicks()
        {
            var host = NewHost();
            // One second of real time at the configured tick rate.
            var ticks = host.AdvanceBy(1f);
            Assert.AreEqual(SimClock.TicksPerSecond, ticks);
            Assert.AreEqual(SimClock.TicksPerSecond, host.World.Clock.CurrentTick.Value);
        }

        [Test]
        public void AdvanceBy_CarriesTheSubTickRemainder_RatherThanDroppingIt()
        {
            var host = NewHost();
            var perTick = 1f / SimClock.TicksPerSecond;

            // Three-quarters of a tick: not enough to fire.
            Assert.AreEqual(0, host.AdvanceBy(perTick * 0.75f), "partial tick must not advance");
            // Another three-quarters: the accumulated 1.5 ticks yields exactly one.
            Assert.AreEqual(1, host.AdvanceBy(perTick * 0.75f), "carried remainder must complete a tick");
            Assert.AreEqual(1, host.World.Clock.CurrentTick.Value);
        }

        [Test]
        public void SubTickFrames_AccumulateInsteadOfBeingDiscarded()
        {
            // The dangerous bug this guards against: dropping the residual instead of
            // carrying it, which makes a stream of small frames advance nothing at all
            // while looking superficially fine at large frame sizes.
            var coarse = NewHost();
            coarse.AdvanceBy(1f);
            var coarseTicks = coarse.World.Clock.CurrentTick.Value;
            UnityEngine.Object.DestroyImmediate(_go);

            var fine = NewHost();
            for (var i = 0; i < 100; i++) fine.AdvanceBy(0.01f);
            var fineTicks = fine.World.Clock.CurrentTick.Value;

            Assert.Greater(fineTicks, 0, "sub-tick frames must accumulate, not round away");

            // Within one tick, and no closer. float seconds do not sum associatively:
            // 100 * 0.01f is 0.99999998s, genuinely a hair under the 1s single frame,
            // so one fewer tick is the correct answer rather than drift. Demanding
            // exact equality here would be asserting a precision the caller never had.
            Assert.LessOrEqual(Math.Abs(coarseTicks - fineTicks), 1,
                $"slicing changed tick count by more than rounding can explain "
                + $"(coarse {coarseTicks}, fine {fineTicks})");
        }

        [Test]
        public void IdenticalCallSequences_ProduceIdenticalState()
        {
            // The guarantee that actually underpins replay: state is a pure function of
            // the tick sequence, so the same calls always give the same world.
            string HashAfterRun()
            {
                var host = NewHost();
                for (var i = 0; i < 37; i++) host.AdvanceBy(0.017f);
                var hash = host.ComputeStateHash();
                var ticks = host.World.Clock.CurrentTick.Value;
                UnityEngine.Object.DestroyImmediate(_go);
                _go = null;
                return $"{ticks}:{hash}";
            }

            var first = HashAfterRun();
            for (var run = 0; run < 5; run++)
            {
                Assert.AreEqual(first, HashAfterRun(), $"run {run} diverged");
            }
        }

        [Test]
        public void TimeScale_Zero_Pauses()
        {
            var host = NewHost();
            host.TimeScale = 0f;
            Assert.AreEqual(0, host.AdvanceBy(5f));
            Assert.AreEqual(0, host.World.Clock.CurrentTick.Value);
        }

        [Test]
        public void TimeScale_IsClampedNonNegative_SoTimeCannotRunBackwards()
        {
            var host = NewHost();
            host.TimeScale = -3f;
            Assert.AreEqual(0f, host.TimeScale);
        }

        [Test]
        public void AdvanceBy_ClampsACatchUpSpike()
        {
            // A multi-minute stall must not translate into minutes of simulated time.
            var host = NewHost();
            var ticks = host.AdvanceBy(600f);
            Assert.Less(ticks, 600 * SimClock.TicksPerSecond,
                "a long stall must be clamped, not fully caught up");
            Assert.Greater(ticks, 0);
        }

        [Test]
        public void AdvanceBy_RejectsNegativeTime()
        {
            var host = NewHost();
            Assert.Throws<ArgumentOutOfRangeException>(() => host.AdvanceBy(-1f));
        }

        [Test]
        public void Operations_BeforeBoot_Throw()
        {
            _go = new GameObject("Unbooted");
            _go.SetActive(false);          // suppress Awake so the host stays unbooted
            var host = _go.AddComponent<SimulationHost>();
            Assert.IsFalse(host.IsBooted);
            Assert.Throws<InvalidOperationException>(() => host.AdvanceBy(1f));
            Assert.Throws<InvalidOperationException>(() => host.ComputeStateHash());
        }

        [Test]
        public void Boot_RejectsNull()
        {
            var host = NewHost();
            Assert.Throws<ArgumentNullException>(() => host.Boot(null));
        }

        [UnityTest]
        public IEnumerator FixedUpdate_AdvancesTheSimulationOverRealFrames()
        {
            // Proves the component is wired into the player loop at all, which no
            // amount of direct AdvanceBy calls can demonstrate.
            var host = NewHost();
            var before = host.World.Clock.CurrentTick.Value;

            for (var i = 0; i < 5; i++) yield return new WaitForFixedUpdate();

            Assert.Greater(host.World.Clock.CurrentTick.Value, before,
                "FixedUpdate should have advanced the simulation clock");
        }
    }
}
