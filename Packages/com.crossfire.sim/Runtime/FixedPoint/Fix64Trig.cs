#nullable enable

namespace Crossfire.Sim.FixedPoint
{
    /// <summary>
    /// Sine and cosine over Q48.16 angles in radians.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A table lookup with linear interpolation between neighbouring entries.
    /// Table plus interpolation is not an approximation of a "real" transcendental
    /// function here — it is the definition. There is nothing to disagree about
    /// across architectures because there is no rounding mode, no FMA
    /// contraction, and no vendor libm involved: an index and a multiply.
    /// </para>
    /// <para>
    /// Accuracy is better than the format can express. Linear interpolation over
    /// a step of 2*pi/4096 carries a worst-case error near h^2/8, roughly 3e-7,
    /// against a Q48.16 step of 1.5e-5 — about a fiftieth of the last bit. The
    /// table's own rounding dominates.
    /// </para>
    /// <para>
    /// Sine stays exactly odd and cosine exactly even — to the bit, not to a
    /// tolerance. Both read the table by the angle's magnitude alone and apply
    /// the sign afterwards, so <c>Sin(-x)</c> cannot be anything other than
    /// <c>-Sin(x)</c>. That matters because Crossfire's board is mirrored
    /// between the two players: a cannon aimed at an angle and its reflection
    /// have to produce reflected trajectories, or one player is playing a
    /// slightly different game.
    /// </para>
    /// <para>
    /// There is deliberately no <c>Atan2</c>. Whether the simulation needs one at
    /// all turns on an open question — aim may arrive as a player input rather
    /// than be computed from a target (see
    /// <c>docs/notes/fixed-point-translation-mapping.md</c>). Adding it before
    /// that is settled would be guessing at a shape.
    /// </para>
    /// </remarks>
    public static class Fix64Trig
    {
        /// <summary>Nearest representable pi.</summary>
        public static readonly Fix64 Pi = Fix64.FromRaw(Fix64TrigTables.PiRaw);

        /// <summary>
        /// Nearest representable full turn. Note this is not <c>Pi + Pi</c>:
        /// each constant is independently the closest Q48.16 value to the real
        /// one, and they land a single step apart.
        /// </summary>
        public static readonly Fix64 TwoPi = Fix64.FromRaw(Fix64TrigTables.TwoPiRaw);

        /// <summary>Nearest representable quarter turn.</summary>
        public static readonly Fix64 HalfPi = Fix64.FromRaw(Fix64TrigTables.HalfPiRaw);

        private const int IndexMask = Fix64TrigTables.Length - 1;

        private const ulong PositionMask =
            ((ulong)Fix64TrigTables.Length << Fix64.FractionalBits) - 1UL;

        private const ulong QuarterTurnPosition =
            (ulong)Fix64TrigTables.QuarterTurn << Fix64.FractionalBits;

        public static Fix64 Sin(Fix64 radians)
        {
            var raw = radians.RawValue;
            var value = Sample(PositionOfMagnitude(raw));

            // Sine is odd, so the sign is folded out before the table is read
            // and folded back after. Reducing a negative angle into the turn and
            // sampling there would also be correct to within a step, but only to
            // within a step: interpolating toward a mirrored entry approaches it
            // from the opposite side and the truncation lands differently. This
            // way the symmetry is structural.
            return raw < 0L ? -value : value;
        }

        /// <summary>
        /// Cosine, sampled a quarter turn along the same table.
        /// </summary>
        /// <remarks>
        /// The offset is applied in table positions rather than as
        /// <c>Sin(radians + HalfPi)</c>, because a quarter turn is exactly 1024
        /// entries whereas <see cref="HalfPi"/> carries the rounding error of
        /// representing pi/2. Shifting the index keeps cosine as accurate as
        /// sine, and keeps it exactly even.
        /// </remarks>
        public static Fix64 Cos(Fix64 radians)
        {
            // Cosine is even, so the sign never enters: the magnitude alone
            // decides the answer.
            return Sample(
                (PositionOfMagnitude(radians.RawValue) + QuarterTurnPosition) & PositionMask);
        }

        /// <summary>
        /// Maps the size of an angle onto the table, as a Q48.16 position whose
        /// whole part is the entry index and whose fraction is the distance to
        /// the next entry.
        /// </summary>
        private static ulong PositionOfMagnitude(long radiansRaw)
        {
            // Only the low bits of the scaled magnitude survive the wrap, so the
            // product may be taken modulo 2^64 and the discarded high bits
            // cannot affect the result. That is what lets an angle of any size
            // reduce without a division.
            var scaled = unchecked(
                Fix64.Magnitude(radiansRaw) * (ulong)Fix64TrigTables.PositionsPerRadianRaw);

            return (scaled >> Fix64.FractionalBits) & PositionMask;
        }

        private static Fix64 Sample(ulong position)
        {
            var index = (int)(position >> Fix64.FractionalBits);
            var fraction = Fix64.FromRawUnchecked((long)(position & (ulong)Fix64.RawFractionMask));

            var start = Fix64.FromRawUnchecked(Fix64TrigTables.Sine[index]);
            var end = Fix64.FromRawUnchecked(Fix64TrigTables.Sine[(index + 1) & IndexMask]);

            return Fix64Math.Lerp(start, end, fraction);
        }
    }
}
