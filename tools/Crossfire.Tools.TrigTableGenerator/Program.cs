#nullable enable

using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace Crossfire.Tools.TrigTableGenerator
{
    /// <summary>
    /// Emits <c>Fix64TrigTables.cs</c>: the Q48.16 sine table and the angle
    /// constants that go with it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This tool is the one place in the project allowed to compute with
    /// doubles, and it is allowed because nothing it computes happens at run
    /// time. It runs once, by hand, and its output is committed source.
    /// </para>
    /// <para>
    /// Only the first quadrant is sampled. The other three are folded out of it
    /// by integer reflection, which makes the table's symmetries exact rather
    /// than merely near-exact: <c>T[n - k] == -T[k]</c> and
    /// <c>T[1024 + k] == T[1024 - k]</c> hold to the bit. Fix64Trig leans on
    /// both to keep sine odd and cosine even, so the folding is load-bearing,
    /// not tidiness.
    /// </para>
    /// </remarks>
    internal static class Program
    {
        private const int TableLength = 4096;
        private const int QuadrantLength = TableLength / 4;
        private const int FractionalBits = 16;
        private const long RawOne = 1L << FractionalBits;
        private const int ValuesPerLine = 8;

        private static int Main(string[] args)
        {
            if (args.Length != 1)
            {
                Console.Error.WriteLine(
                    "usage: Crossfire.Tools.TrigTableGenerator <output-path-of-Fix64TrigTables.cs>");
                return 1;
            }

            var table = BuildTable();
            File.WriteAllText(args[0], Render(table), new UTF8Encoding(false));

            Console.WriteLine("Wrote " + TableLength + " entries to " + args[0] + ".");
            Console.WriteLine("Sanity: T[0]=" + table[0]
                + " T[1024]=" + table[QuadrantLength]
                + " T[2048]=" + table[TableLength / 2]
                + " T[3072]=" + table[3 * QuadrantLength] + ".");

            return 0;
        }

        private static long[] BuildTable()
        {
            // Sample [0, pi/2] inclusive: the endpoint doubles as T[1024] and as
            // the reflection pivot for the second quadrant.
            var quadrant = new long[QuadrantLength + 1];

            for (var index = 0; index <= QuadrantLength; index++)
            {
                var angle = 2.0 * Math.PI * index / TableLength;
                quadrant[index] = (long)Math.Round(
                    Math.Sin(angle) * RawOne,
                    MidpointRounding.AwayFromZero);
            }

            var table = new long[TableLength];

            for (var index = 0; index < QuadrantLength; index++)
            {
                table[index] = quadrant[index];
                table[QuadrantLength + index] = quadrant[QuadrantLength - index];
                table[(2 * QuadrantLength) + index] = -quadrant[index];
                table[(3 * QuadrantLength) + index] = -quadrant[QuadrantLength - index];
            }

            return table;
        }

        private static string Render(long[] table)
        {
            var source = new StringBuilder();

            source.Append(
@"#nullable enable

namespace Crossfire.Sim.FixedPoint
{
    /// <summary>
    /// Generated Q48.16 trigonometry data. Do not edit by hand.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Produced by <c>tools/Crossfire.Tools.TrigTableGenerator</c>:
    /// </para>
    /// <code>
    /// dotnet run --project tools/Crossfire.Tools.TrigTableGenerator -- Packages/com.crossfire.sim/Runtime/FixedPoint/Fix64TrigTables.cs
    /// </code>
    /// <para>
    /// The committed table is the authority, not the tool. It is verified in
    /// place by integer-only invariant tests — symmetry, monotonicity, the
    /// Pythagorean identity — and locked byte for byte by the golden-vector
    /// hash. Regenerating is how the table is explained, not how it is trusted.
    /// </para>
    /// </remarks>
    internal static class Fix64TrigTables
    {
        /// <summary>Entries spanning one full turn.</summary>
        internal const int Length = " + TableLength.ToString(CultureInfo.InvariantCulture) + @";

        /// <summary>Entries spanning a quarter turn, the offset from sine to cosine.</summary>
        internal const int QuarterTurn = " + QuadrantLength.ToString(CultureInfo.InvariantCulture) + @";

");

            AppendConstant(
                source,
                "PiRaw",
                "pi",
                Math.PI);

            AppendConstant(
                source,
                "TwoPiRaw",
                "a full turn in radians",
                2.0 * Math.PI);

            AppendConstant(
                source,
                "HalfPiRaw",
                "a quarter turn in radians",
                0.5 * Math.PI);

            AppendConstant(
                source,
                "PositionsPerRadianRaw",
                "table positions per radian, the scale that turns an angle into a table index",
                TableLength / (2.0 * Math.PI));

            source.Append(
@"        /// <summary>sin(2 * pi * k / " + TableLength.ToString(CultureInfo.InvariantCulture) + @"), scaled by 2^16.</summary>
        internal static readonly long[] Sine =
        {
");

            for (var index = 0; index < table.Length; index += ValuesPerLine)
            {
                source.Append("            ");

                for (var offset = 0; offset < ValuesPerLine; offset++)
                {
                    source.Append(table[index + offset].ToString(CultureInfo.InvariantCulture));
                    source.Append(',');

                    if (offset < ValuesPerLine - 1)
                    {
                        source.Append(' ');
                    }
                }

                source.Append('\n');
            }

            source.Append(
@"        };
    }
}
");

            // .gitattributes pins *.cs to LF, so emit LF regardless of the host.
            return source.ToString().Replace("\r\n", "\n");
        }

        private static void AppendConstant(
            StringBuilder source,
            string name,
            string description,
            double value)
        {
            var raw = (long)Math.Round(value * RawOne, MidpointRounding.AwayFromZero);

            Console.WriteLine(name + " = " + raw.ToString(CultureInfo.InvariantCulture)
                + "  (" + value.ToString("R", CultureInfo.InvariantCulture) + ")");

            source.Append("        /// <summary>Nearest Q48.16 value to ")
                .Append(description)
                .Append(".</summary>\n")
                .Append("        internal const long ")
                .Append(name)
                .Append(" = ")
                .Append(raw.ToString(CultureInfo.InvariantCulture))
                .Append("L;\n\n");
        }
    }
}
