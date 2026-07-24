#nullable enable

using System;
using System.Globalization;
using System.Text;

namespace Crossfire.Sim.Determinism
{
    /// <summary>
    /// What one run of the simulation did, tick by tick: a state hash for every
    /// tick, and one digest folding the whole history together.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A trace is the evidence a run produces. Two machines that agree produce
    /// byte-identical traces; two that disagree produce traces that first differ
    /// at the exact tick the divergence opened. That locality is the point —
    /// "the two phones disagree somewhere in three thousand ticks" is a mystery,
    /// and "they disagree at tick 1841" is a bug you can put a breakpoint on.
    /// </para>
    /// <para>
    /// The digest is folded with <see cref="Simulation.MatchStateHash.Fold"/>,
    /// the same mixing that produced each tick's hash, so there is one hashing
    /// implementation in the project rather than two that could drift apart.
    /// </para>
    /// </remarks>
    public sealed class DeterminismTrace
    {
        /// <summary>Identifies the format, so an old artifact fails loudly rather than oddly.</summary>
        private const string Header = "crossfire-determinism-trace/1";

        private readonly ulong[] _tickHashes;

        internal DeterminismTrace(ulong[] tickHashes, ulong digest)
        {
            _tickHashes = tickHashes;
            Digest = digest;
        }

        /// <summary>Every tick's hash folded into one number.</summary>
        public ulong Digest { get; }

        public int TickCount
        {
            get { return _tickHashes.Length; }
        }

        /// <summary>The hash after the given tick.</summary>
        public ulong HashAt(int tick)
        {
            if (tick < 0 || tick >= _tickHashes.Length)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(tick),
                    tick,
                    "The trace covers ticks 0 through " + (_tickHashes.Length - 1) + ".");
            }

            return _tickHashes[tick];
        }

        /// <summary>
        /// The trace as text: one fixed-width hexadecimal hash per line.
        /// </summary>
        /// <remarks>
        /// Text rather than binary so that comparing two of them is a job for
        /// <c>diff</c> — which any continuous-integration runner already has, and
        /// which reports the first differing line, which is the first differing
        /// tick. Fixed width so the line number and the tick number stay in step
        /// and a truncated file cannot masquerade as a shorter run.
        /// </remarks>
        public string ToText()
        {
            var text = new StringBuilder();

            text.Append(Header).Append('\n');
            text.Append("ticks ")
                .Append(_tickHashes.Length.ToString(CultureInfo.InvariantCulture))
                .Append('\n');
            text.Append("digest ")
                .Append(Digest.ToString("X16", CultureInfo.InvariantCulture))
                .Append('\n');

            for (var tick = 0; tick < _tickHashes.Length; tick++)
            {
                text.Append(_tickHashes[tick].ToString("X16", CultureInfo.InvariantCulture))
                    .Append('\n');
            }

            return text.ToString();
        }

        public static DeterminismTrace Parse(string text)
        {
            if (text == null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            var lines = text.Replace("\r\n", "\n").Split('\n');

            if (lines.Length < 3 || lines[0] != Header)
            {
                throw new FormatException(
                    "Not a determinism trace, or written by a different version of the harness.");
            }

            var declaredCount = ParsePrefixed(lines[1], "ticks ");
            var declaredDigest = ParseHex(lines[2], "digest ");

            var hashes = new ulong[(int)declaredCount];

            for (var tick = 0; tick < hashes.Length; tick++)
            {
                var line = tick + 3;

                if (line >= lines.Length)
                {
                    throw new FormatException(
                        "The trace claims " + declaredCount + " ticks but holds " + tick + ".");
                }

                hashes[tick] = ulong.Parse(
                    lines[line],
                    NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture);
            }

            return new DeterminismTrace(hashes, declaredDigest);
        }

        private static long ParsePrefixed(string line, string prefix)
        {
            if (!line.StartsWith(prefix, StringComparison.Ordinal))
            {
                throw new FormatException("Expected a line beginning '" + prefix + "'.");
            }

            return long.Parse(
                line.Substring(prefix.Length),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture);
        }

        private static ulong ParseHex(string line, string prefix)
        {
            if (!line.StartsWith(prefix, StringComparison.Ordinal))
            {
                throw new FormatException("Expected a line beginning '" + prefix + "'.");
            }

            return ulong.Parse(
                line.Substring(prefix.Length),
                NumberStyles.HexNumber,
                CultureInfo.InvariantCulture);
        }
    }
}
