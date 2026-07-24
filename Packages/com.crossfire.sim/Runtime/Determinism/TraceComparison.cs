#nullable enable

using System;
using System.Globalization;

namespace Crossfire.Sim.Determinism
{
    /// <summary>
    /// The verdict on two runs: whether they played the same match, and if not,
    /// exactly where they stopped agreeing.
    /// </summary>
    /// <remarks>
    /// Reporting the <em>first</em> divergent tick rather than the last, or a
    /// count, is the whole value. A desync propagates — one differing bit at
    /// tick 1841 makes every tick after it differ too — so the last difference
    /// tells you nothing and the count tells you only how long ago it happened.
    /// The first one is the one with the cause still attached to it.
    /// </remarks>
    public readonly struct TraceComparison
    {
        private TraceComparison(
            bool agree,
            int firstDivergentTick,
            ulong expectedHash,
            ulong actualHash,
            string summary)
        {
            Agree = agree;
            FirstDivergentTick = firstDivergentTick;
            ExpectedHash = expectedHash;
            ActualHash = actualHash;
            Summary = summary;
        }

        /// <summary>True when the two runs are byte-identical throughout.</summary>
        public bool Agree { get; }

        /// <summary>The first tick whose state differs, or -1 when they agree.</summary>
        public int FirstDivergentTick { get; }

        public ulong ExpectedHash { get; }

        public ulong ActualHash { get; }

        /// <summary>A line fit to put in a failing build's output.</summary>
        public string Summary { get; }

        public static TraceComparison Compare(DeterminismTrace expected, DeterminismTrace actual)
        {
            if (expected == null)
            {
                throw new ArgumentNullException(nameof(expected));
            }

            if (actual == null)
            {
                throw new ArgumentNullException(nameof(actual));
            }

            var shared = Math.Min(expected.TickCount, actual.TickCount);

            for (var tick = 0; tick < shared; tick++)
            {
                var expectedHash = expected.HashAt(tick);
                var actualHash = actual.HashAt(tick);

                if (expectedHash == actualHash)
                {
                    continue;
                }

                return new TraceComparison(
                    false,
                    tick,
                    expectedHash,
                    actualHash,
                    "The two runs diverged at tick " + tick.ToString(CultureInfo.InvariantCulture)
                    + ": expected state hash 0x" + expectedHash.ToString("X16", CultureInfo.InvariantCulture)
                    + ", got 0x" + actualHash.ToString("X16", CultureInfo.InvariantCulture)
                    + ". Ticks 0 through " + (tick - 1).ToString(CultureInfo.InvariantCulture)
                    + " agreed, so the cause is in that tick.");
            }

            // Matching prefixes but different lengths still means they did not
            // play the same match — one of them stopped early.
            if (expected.TickCount != actual.TickCount)
            {
                return new TraceComparison(
                    false,
                    shared,
                    0UL,
                    0UL,
                    "The two runs agreed for all "
                    + shared.ToString(CultureInfo.InvariantCulture)
                    + " shared ticks but ran to different lengths: "
                    + expected.TickCount.ToString(CultureInfo.InvariantCulture)
                    + " against "
                    + actual.TickCount.ToString(CultureInfo.InvariantCulture)
                    + ". One of them stopped early.");
            }

            if (expected.Digest != actual.Digest)
            {
                // Every tick matched but the digests do not, which means the
                // folding itself is inconsistent rather than the simulation.
                return new TraceComparison(
                    false,
                    -1,
                    expected.Digest,
                    actual.Digest,
                    "Every tick agreed but the digests differ, so the fault is in "
                    + "how the traces were folded rather than in the simulation.");
            }

            return new TraceComparison(
                true,
                -1,
                expected.Digest,
                actual.Digest,
                "The two runs agreed at every one of "
                + expected.TickCount.ToString(CultureInfo.InvariantCulture)
                + " ticks.");
        }
    }
}
