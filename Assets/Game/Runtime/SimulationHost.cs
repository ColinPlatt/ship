using System;
using Ship.Domain;
using Ship.Geography;
using Ship.Navigation;
using Ship.Simulation;
using UnityEngine;

namespace Ship.Unity.Runtime
{
    /// <summary>
    /// The single seam between Unity's frame loop and the deterministic simulation.
    /// Owns the authoritative <see cref="WorldState"/> and advances it in whole ticks.
    /// </summary>
    /// <remarks>
    /// <para>
    /// PLAN.md section 3 requires the simulation to be replayable, and section 6 that
    /// paths are followed with "deterministic fixed-tick kinematics; Unity physics is
    /// presentation-only". Both depend on one rule enforced here: <b>simulation time
    /// never depends on frame timing.</b>
    /// </para>
    /// <para>
    /// Wall-clock time is accumulated into a residual and converted to a whole number
    /// of ticks; the remainder carries to the next frame, so a long frame produces
    /// more ticks rather than a larger tick. Nothing here feeds a float into the
    /// simulation: the residual only decides <em>how many</em> integer ticks to run.
    /// </para>
    /// <para>
    /// <b>What is guaranteed.</b> Simulation state is a pure function of the tick
    /// sequence, so a given sequence of <see cref="AdvanceBy"/> calls always produces
    /// the same state, and elapsed real time is never silently discarded — a stream of
    /// sub-tick frames accumulates and eventually fires, rather than rounding to zero
    /// forever.
    /// </para>
    /// <para>
    /// <b>What is not, and cannot be.</b> Two different slicings of "the same" elapsed
    /// time may differ by a tick. The inputs are <c>float</c> seconds from Unity, and
    /// float seconds do not sum associatively: one hundred frames of <c>0.01f</c> total
    /// 0.99999998 s, not 1 s, and therefore correctly yield one tick fewer than a single
    /// 1 s frame. That is the input being imprecise, not the clock drifting, and no
    /// accumulation strategy here can recover precision the caller never had.
    /// </para>
    /// <para>
    /// This distinction is why replay does not record wall-clock time. It records ticks
    /// and commands, and <c>SimClock</c> guarantees identical results for an identical
    /// tick sequence — see
    /// <c>DeterminismTests.SameCommands_DifferentTickBatching_ProduceIdenticalStateHash</c>,
    /// which operates on tick counts and is unaffected by any of this.
    /// </para>
    /// </remarks>
    [DisallowMultipleComponent]
    [AddComponentMenu("Ship/Simulation Host")]
    public sealed class SimulationHost : MonoBehaviour
    {
        [SerializeField]
        [Tooltip("Simulation speed multiplier. 0 pauses. Applied to elapsed real time before " +
                 "conversion to ticks, so it never changes the size of a tick.")]
        private float _timeScale = 1f;

        [SerializeField]
        [Tooltip("Upper bound on ticks simulated in a single frame. Prevents a long stall " +
                 "(breakpoint, asset load) from turning into an unbounded catch-up spiral.")]
        private int _maxTicksPerFrame = 200;

        private double _residualSeconds;

        /// <summary>The authoritative world. Null until <see cref="Boot"/> has run.</summary>
        public WorldState World { get; private set; }

        /// <summary>
        /// Tide in force for this session. Never null once booted.
        /// </summary>
        /// <remarks>
        /// PLAN.md section 6 specifies discrete tidal windows as the first tide model,
        /// with continuous prediction deferred until the basic depth and clearance
        /// constraints are correct. This is that first model.
        /// </remarks>
        public DiscreteTideModel Tide { get; private set; }

        /// <summary>
        /// Water level at the current tick, in the tile's vertical datum. This is what
        /// navigation checks depth against and what the water surface renders at, so
        /// both agree by construction rather than by coincidence.
        /// </summary>
        public ElevationCm CurrentTideLevel
        {
            get
            {
                if (!IsBooted) throw new InvalidOperationException("SimulationHost has not been booted.");
                return Tide.LevelAt(World.Clock.CurrentTick);
            }
        }

        /// <summary>
        /// Placeholder tidal cycle: a semidiurnal rise and fall roughly matching the
        /// Brittany coast's scale, ~4 m range over a ~12.4 h period.
        /// </summary>
        /// <remarks>
        /// <b>Not a prediction.</b> These are plausible numbers for making tide-dependent
        /// behaviour visible and testable, not harmonic constituents for Lorient. ADR-0002
        /// records that the tide datum's compatibility with the elevation data is an
        /// unverified working assumption; until that is resolved, a real tide table would
        /// imply an accuracy this project cannot currently claim.
        /// </remarks>
        public static DiscreteTideModel CreatePlaceholderTide()
        {
            // 12.4 h semidiurnal period at 20 ticks/s, split into four bands.
            const long periodTicks = (long)(12.4 * 3600) * SimClock.TicksPerSecond;
            var band = periodTicks / 4;

            return new DiscreteTideModel(new[]
            {
                new TideBand(band, new ElevationCm(-200), IsTransitWindow: false),  // low water
                new TideBand(band, new ElevationCm(0), IsTransitWindow: true),      // flood
                new TideBand(band, new ElevationCm(200), IsTransitWindow: true),    // high water
                new TideBand(band, new ElevationCm(0), IsTransitWindow: true),      // ebb
            });
        }

        /// <summary>True once a world exists and ticking is possible.</summary>
        public bool IsBooted => World != null;

        /// <summary>Total ticks advanced since boot; useful for tests and diagnostics.</summary>
        public long TicksAdvanced { get; private set; }

        public float TimeScale
        {
            get => _timeScale;
            set => _timeScale = Mathf.Max(0f, value);
        }

        /// <summary>
        /// Install a world. Separate from <c>Awake</c> so tests and future save-loading can
        /// supply a specific world rather than always getting a freshly seeded one.
        /// </summary>
        public void Boot(WorldState world, DiscreteTideModel tide = null)
        {
            World = world ?? throw new ArgumentNullException(nameof(world));
            Tide = tide ?? CreatePlaceholderTide();
            _residualSeconds = 0;
            TicksAdvanced = 0;
        }

        private void Awake()
        {
            if (!IsBooted)
            {
                Boot(CreateDefaultWorld());
            }
        }

        private void FixedUpdate()
        {
            if (!IsBooted) return;
            AdvanceBy(Time.fixedDeltaTime);
        }

        /// <summary>
        /// Advance by a wall-clock duration. Public so tests can drive the host with an
        /// explicit schedule instead of waiting on real frames.
        /// </summary>
        /// <returns>Number of ticks actually simulated.</returns>
        public long AdvanceBy(float realSeconds)
        {
            if (!IsBooted) throw new InvalidOperationException("SimulationHost has not been booted.");
            if (realSeconds < 0f) throw new ArgumentOutOfRangeException(nameof(realSeconds));

            _residualSeconds += realSeconds * _timeScale;

            var secondsPerTick = 1.0 / SimClock.TicksPerSecond;
            var due = (long)(_residualSeconds / secondsPerTick);
            if (due <= 0) return 0;

            var clamped = due;
            if (clamped > _maxTicksPerFrame)
            {
                clamped = _maxTicksPerFrame;
                // Drop the excess rather than carrying it: catching up on a multi-second
                // stall would produce a burst of ticks the player never experiences, and
                // the simulation is authoritative over its own clock, not over real time.
                _residualSeconds = 0;
            }
            else
            {
                _residualSeconds -= due * secondsPerTick;
            }

            World.Clock.AdvanceTicks(clamped, null);
            TicksAdvanced += clamped;
            return clamped;
        }

        /// <summary>Canonical hash of the current world; the determinism check-point.</summary>
        public string ComputeStateHash()
        {
            if (!IsBooted) throw new InvalidOperationException("SimulationHost has not been booted.");
            return StateHash.Compute(World);
        }

        /// <summary>
        /// Minimal placeholder world so dropping the component into a scene does something
        /// observable. Real content comes from the definition catalog and a decoded tile
        /// once M1 wires those up; the flat elevation source is the documented M0 seam.
        /// </summary>
        private static WorldState CreateDefaultWorld()
        {
            var catalog = new DefinitionCatalog(Array.Empty<DefinitionBase>());
            var elevation = new InMemoryBaseElevationSource(flatElevationCm: -1_000);
            return new WorldState(catalog, elevation, Money.FromMinorUnits(1_000_000));
        }
    }
}
