#nullable enable

using System;

namespace Crossfire.Sim.Tests.Guards.Poison
{
    /// <summary>
    /// Floating-point code written on purpose, so that the guard can be caught
    /// failing to catch it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A guard that reports nothing looks exactly like a guard that is working.
    /// The only way to tell them apart is to hand it something it must reject.
    /// This type is that something: five members, each reaching a float by a
    /// different route, so that a regression in any one detection path shows up
    /// as a named failure rather than as continued silence.
    /// </para>
    /// <para>
    /// It sits in the test assembly rather than the simulation, and the guard is
    /// pointed at it by namespace. Nothing here is compiled into the game.
    /// </para>
    /// </remarks>
    internal static class DeliberatelyFloatingPoint
    {
        /// <summary>Reached through the field signature.</summary>
        internal static double DriftingScale = 0.5;

        /// <summary>Reached through the return type.</summary>
        internal static float ReturnsAFloat()
        {
            return 1;
        }

        /// <summary>Reached through a parameter type.</summary>
        internal static long TakesAFloat(float value)
        {
            return (long)value;
        }

        /// <summary>
        /// Reached through a local variable: the accumulator is carried across
        /// iterations, so it occupies a slot in optimised builds too.
        /// </summary>
        internal static long AccumulatesInDouble(long value)
        {
            double accumulator = 0;

            for (var index = 0; index < 4; index++)
            {
                accumulator += index;
            }

            return value + (long)accumulator;
        }

        /// <summary>
        /// The case the whole IL walk exists for. Takes an integer, returns an
        /// integer, declares nothing, mentions no floating-point type — and
        /// computes its answer in double precision. Signature and local checks
        /// both see a clean method; the instruction stream shows a widening
        /// conversion and a call into <c>float64 Sqrt(float64)</c>.
        /// </summary>
        internal static long SmuggledThroughACall(long value)
        {
            return (long)Math.Sqrt(value);
        }
    }
}
