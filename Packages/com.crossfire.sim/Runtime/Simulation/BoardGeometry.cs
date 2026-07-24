#nullable enable

using Crossfire.Sim.FixedPoint;

namespace Crossfire.Sim.Simulation
{
    /// <summary>Which player a thing belongs to, or which end of the board it is at.</summary>
    public enum PlayerSlot
    {
        Bottom = 0,
        Top = 1,
    }

    /// <summary>The recessed area behind a goal line, or neither of them.</summary>
    public enum BoardEnd
    {
        None = 0,
        Bottom = 1,
        Top = 2,
    }

    /// <summary>
    /// The playfield: its outline, its walls, its goals, and where the cannons
    /// sit behind them.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The shape is the prototype's, and the tickets asked whether to keep it or
    /// swap to the canonical soccer-field rectangle. Reading the actual vertices
    /// makes that less of a choice than it looked: the board is 28 long and 8.2
    /// across at midfield, tapering to 4.4 at each end. That is a soccer field
    /// whose corners are cut — and the taper does the job the 1987 edition's
    /// dome does, funnelling balls and pucks back toward the ends rather than
    /// letting them sit dead in a corner. Keeping it is both the canon-faithful
    /// answer and the one that preserves what the prototype's physics constants
    /// were tuned against. Revisit at Ticket 10, when the board is something
    /// players look at rather than something pucks bounce off.
    /// </para>
    /// <para>
    /// Coordinates are board-space: x across, y along, origin at centre. The
    /// bottom player defends negative y. The two halves are exact mirrors, which
    /// is the fairness property <see cref="Fix64"/>'s rounding rule exists to
    /// protect.
    /// </para>
    /// </remarks>
    public static class BoardGeometry
    {
        private static readonly Fix64 EndHalfWidth = Fix64.FromFraction(22, 10);

        private static readonly Fix64 SideHalfWidth = Fix64.FromFraction(41, 10);

        private static readonly Fix64 EndDistance = Fix64.FromInt(14);

        private static readonly Fix64 SideDistance = Fix64.FromFraction(885, 100);

        /// <summary>How far off centre a goal mouth reaches.</summary>
        private static readonly Fix64 BasinHalfWidth = Fix64.FromFraction(203, 100);

        /// <summary>How far along the board a goal mouth begins.</summary>
        private static readonly Fix64 BasinDistance = Fix64.FromFraction(1363, 100);

        /// <summary>
        /// The outline, wound counter-clockwise.
        /// </summary>
        /// <remarks>
        /// The winding is load-bearing: <see cref="InwardNormals"/> takes the
        /// left-hand perpendicular of each edge, which points into the board
        /// only for this direction of travel.
        /// </remarks>
        public static readonly Fix64Vector2[] Outline =
        {
            new Fix64Vector2(-EndHalfWidth, -EndDistance),
            new Fix64Vector2(EndHalfWidth, -EndDistance),
            new Fix64Vector2(SideHalfWidth, -SideDistance),
            new Fix64Vector2(SideHalfWidth, SideDistance),
            new Fix64Vector2(EndHalfWidth, EndDistance),
            new Fix64Vector2(-EndHalfWidth, EndDistance),
            new Fix64Vector2(-SideHalfWidth, SideDistance),
            new Fix64Vector2(-SideHalfWidth, -SideDistance),
        };

        /// <summary>
        /// The inward unit normal of each wall, computed once at startup.
        /// </summary>
        /// <remarks>
        /// Integer arithmetic gives the same normals on every machine, so these
        /// can be derived here rather than generated offline — and deriving them
        /// means the outline above is the single place the board's shape is
        /// stated.
        /// </remarks>
        public static readonly Fix64Vector2[] InwardNormals =
            Fix64Polygon.InwardEdgeNormals(Outline);

        /// <summary>Where each cannon sits: behind its own goal, off the playfield.</summary>
        public static readonly Fix64Vector2 BottomCannon =
            new Fix64Vector2(Fix64.Zero, -Fix64.FromFraction(1432, 100));

        public static readonly Fix64Vector2 TopCannon =
            new Fix64Vector2(Fix64.Zero, Fix64.FromFraction(1432, 100));

        public static Fix64Vector2 CannonPosition(PlayerSlot slot)
        {
            return slot == PlayerSlot.Bottom ? BottomCannon : TopCannon;
        }

        /// <summary>
        /// The direction a cannon fires when aimed at the given angle.
        /// </summary>
        /// <remarks>
        /// Zero is straight down the board, away from the firing player.
        /// Positive swings the same way for both, so the two halves stay exact
        /// mirrors of each other: the top player's shot is the bottom player's
        /// shot negated, to the bit.
        /// </remarks>
        public static Fix64Vector2 FireDirection(PlayerSlot slot, Fix64 aimRadians)
        {
            var forward = new Fix64Vector2(
                Fix64Trig.Sin(aimRadians),
                Fix64Trig.Cos(aimRadians));

            return slot == PlayerSlot.Bottom ? forward : -forward;
        }

        /// <summary>Which goal a position is inside, if either.</summary>
        public static BoardEnd EndAt(Fix64Vector2 position)
        {
            if (Fix64Math.Abs(position.X) > BasinHalfWidth)
            {
                return BoardEnd.None;
            }

            if (position.Y <= -BasinDistance)
            {
                return BoardEnd.Bottom;
            }

            return position.Y >= BasinDistance ? BoardEnd.Top : BoardEnd.None;
        }

        /// <summary>
        /// Who scores when a puck reaches this end. A puck driven into the far
        /// goal is a point for the player who drove it there.
        /// </summary>
        public static PlayerSlot ScorerFor(BoardEnd end)
        {
            return end == BoardEnd.Top ? PlayerSlot.Bottom : PlayerSlot.Top;
        }

        /// <summary>
        /// Whose ball tray this end feeds. The board returns spent balls to the
        /// player they rolled back to, which is the end they came to rest in.
        /// </summary>
        public static PlayerSlot CollectorFor(BoardEnd end)
        {
            return end == BoardEnd.Bottom ? PlayerSlot.Bottom : PlayerSlot.Top;
        }

        /// <summary>
        /// The end a spent ball is nearest, for one that has to be retired
        /// without having reached a goal at all.
        /// </summary>
        public static PlayerSlot NearestEnd(Fix64Vector2 position)
        {
            return position.Y < Fix64.Zero ? PlayerSlot.Bottom : PlayerSlot.Top;
        }

        /// <summary>
        /// Whether a body of the given radius fits entirely inside the walls.
        /// </summary>
        public static bool Contains(Fix64Vector2 position, Fix64 radius)
        {
            for (var index = 0; index < Outline.Length; index++)
            {
                var toEdge = Fix64Vector2.Dot(position - Outline[index], InwardNormals[index]);

                if (toEdge < radius)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
