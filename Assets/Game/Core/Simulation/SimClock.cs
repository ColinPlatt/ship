using System;
using Ship.Domain;

namespace Ship.Simulation
{
    [Flags]
    public enum CadenceFlags
    {
        None = 0,
        Local = 1 << 0,        // 5 Hz manoeuvring/local kinematics
        Operational = 1 << 1,  // once per simulated minute
        Strategic = 1 << 2,    // once per simulated day
    }

    /// <summary>
    /// The single authoritative integer simulation clock (PLAN.md section 3). Render frame rate never
    /// changes results: <see cref="AdvanceTicks"/> always processes ticks one at a time in a plain
    /// loop, so advancing by N ticks in a single call is byte-for-byte equivalent to N calls advancing
    /// by one tick each - this is what the fixed-clock determinism ("independent of tick batching")
    /// test relies on. TicksPerSecond is a fixed base resolution finer than any scheduled cadence;
    /// the three cadences from PLAN.md section 3 ("local manoeuvring at 5 Hz, operational work at one
    /// simulated minute, strategic/economic work at one simulated day") are derived from it.
    /// </summary>
    public sealed class SimClock
    {
        public const long TicksPerSecond = 20;
        public const long LocalCadenceTicks = TicksPerSecond / 5;                    // 5 Hz
        public const long OperationalCadenceTicks = TicksPerSecond * 60;             // 1 sim-minute
        public const long StrategicCadenceTicks = TicksPerSecond * 60 * 60 * 24;     // 1 sim-day

        public SimTick CurrentTick { get; private set; }

        public SimClock(SimTick startTick = default)
        {
            CurrentTick = startTick;
        }

        /// <summary>Advances the clock by exactly <paramref name="tickCount"/> ticks, invoking
        /// <paramref name="onTick"/> once per elapsed tick with the flags for cadences firing on that
        /// tick. Never call this with a negative count.</summary>
        public void AdvanceTicks(long tickCount, Action<SimTick, CadenceFlags>? onTick)
        {
            if (tickCount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(tickCount), "tickCount must not be negative.");
            }

            for (long i = 0; i < tickCount; i++)
            {
                CurrentTick = checked(CurrentTick + 1);
                onTick?.Invoke(CurrentTick, CadenceFor(CurrentTick.Value));
            }
        }

        public static CadenceFlags CadenceFor(long absoluteTick)
        {
            var flags = CadenceFlags.None;
            if (absoluteTick % LocalCadenceTicks == 0) flags |= CadenceFlags.Local;
            if (absoluteTick % OperationalCadenceTicks == 0) flags |= CadenceFlags.Operational;
            if (absoluteTick % StrategicCadenceTicks == 0) flags |= CadenceFlags.Strategic;
            return flags;
        }
    }
}
