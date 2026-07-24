#nullable enable

using System;

namespace Crossfire.Sim
{
    /// <summary>
    /// Advances the authoritative simulation at a fixed rate, independently of
    /// how often a presentation frame is rendered.
    /// </summary>
    public sealed class FixedStepSimulationLoop
    {
        private static readonly Action<long> EmptyTick = _ => { };

        private readonly int _ticksPerSecond;
        private readonly Action<long> _tick;
        private long _accumulatedTickUnits;

        public FixedStepSimulationLoop(int ticksPerSecond, Action<long>? tick = null)
        {
            if (ticksPerSecond <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(ticksPerSecond),
                    ticksPerSecond,
                    "The simulation tick rate must be positive.");
            }

            _ticksPerSecond = ticksPerSecond;
            _tick = tick ?? EmptyTick;
        }

        public long TickCount { get; private set; }

        public void Advance(TimeSpan elapsed)
        {
            if (elapsed < TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(elapsed),
                    elapsed,
                    "Elapsed time cannot be negative.");
            }

            var elapsedTickUnits = checked(elapsed.Ticks * _ticksPerSecond);
            _accumulatedTickUnits = checked(_accumulatedTickUnits + elapsedTickUnits);

            while (_accumulatedTickUnits >= TimeSpan.TicksPerSecond)
            {
                _tick(TickCount);
                TickCount = checked(TickCount + 1);
                _accumulatedTickUnits -= TimeSpan.TicksPerSecond;
            }
        }
    }
}
