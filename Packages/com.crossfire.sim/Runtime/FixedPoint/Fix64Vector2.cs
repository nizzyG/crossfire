#nullable enable

using System;

namespace Crossfire.Sim.FixedPoint
{
    /// <summary>
    /// A two-dimensional vector of <see cref="Fix64"/> components — every
    /// position, velocity and impulse the simulation deals in.
    /// </summary>
    public readonly struct Fix64Vector2 : IEquatable<Fix64Vector2>
    {
        public static readonly Fix64Vector2 Zero = new Fix64Vector2(Fix64.Zero, Fix64.Zero);
        public static readonly Fix64Vector2 One = new Fix64Vector2(Fix64.One, Fix64.One);
        public static readonly Fix64Vector2 UnitX = new Fix64Vector2(Fix64.One, Fix64.Zero);
        public static readonly Fix64Vector2 UnitY = new Fix64Vector2(Fix64.Zero, Fix64.One);

        public Fix64Vector2(Fix64 x, Fix64 y)
        {
            X = x;
            Y = y;
        }

        public Fix64 X { get; }

        public Fix64 Y { get; }

        public static Fix64Vector2 operator +(Fix64Vector2 left, Fix64Vector2 right)
        {
            return new Fix64Vector2(left.X + right.X, left.Y + right.Y);
        }

        public static Fix64Vector2 operator -(Fix64Vector2 left, Fix64Vector2 right)
        {
            return new Fix64Vector2(left.X - right.X, left.Y - right.Y);
        }

        public static Fix64Vector2 operator -(Fix64Vector2 value)
        {
            return new Fix64Vector2(-value.X, -value.Y);
        }

        public static Fix64Vector2 operator *(Fix64Vector2 vector, Fix64 scalar)
        {
            return new Fix64Vector2(vector.X * scalar, vector.Y * scalar);
        }

        public static Fix64Vector2 operator *(Fix64 scalar, Fix64Vector2 vector)
        {
            return vector * scalar;
        }

        public static Fix64Vector2 operator /(Fix64Vector2 vector, Fix64 scalar)
        {
            return new Fix64Vector2(vector.X / scalar, vector.Y / scalar);
        }

        public static bool operator ==(Fix64Vector2 left, Fix64Vector2 right)
        {
            return left.Equals(right);
        }

        public static bool operator !=(Fix64Vector2 left, Fix64Vector2 right)
        {
            return !left.Equals(right);
        }

        public static Fix64 Dot(Fix64Vector2 left, Fix64Vector2 right)
        {
            return (left.X * right.X) + (left.Y * right.Y);
        }

        /// <summary>
        /// The scalar two-dimensional cross product, <c>left.X * right.Y -
        /// left.Y * right.X</c>. The signed area that turns a lever arm and an
        /// impulse into the angular kick a struck puck takes.
        /// </summary>
        public static Fix64 Cross(Fix64Vector2 left, Fix64Vector2 right)
        {
            return (left.X * right.Y) - (left.Y * right.X);
        }

        public static Fix64 Distance(Fix64Vector2 from, Fix64Vector2 to)
        {
            return (to - from).Length();
        }

        public static Fix64 DistanceSquared(Fix64Vector2 from, Fix64Vector2 to)
        {
            return (to - from).LengthSquared();
        }

        public static Fix64Vector2 Lerp(Fix64Vector2 start, Fix64Vector2 end, Fix64 amount)
        {
            return new Fix64Vector2(
                Fix64Math.Lerp(start.X, end.X, amount),
                Fix64Math.Lerp(start.Y, end.Y, amount));
        }

        /// <summary>
        /// Squared magnitude, for comparisons that do not need a square root.
        /// </summary>
        /// <remarks>
        /// Each component is squared in the format, so this truncates twice
        /// where <see cref="Length"/> truncates once. Comparing
        /// <c>LengthSquared()</c> against a squared threshold is sound;
        /// comparing it against <c>Length() * Length()</c> can differ in the
        /// last bit, and nothing in the simulation should depend on that.
        /// </remarks>
        public Fix64 LengthSquared()
        {
            return (X * X) + (Y * Y);
        }

        /// <summary>
        /// Magnitude, computed at full internal width.
        /// </summary>
        /// <remarks>
        /// The component squares are summed as a 128-bit value and rooted
        /// there, never passing through the format in between. Since the raw
        /// values are already scaled by 2^16, their squares carry 2^32 and the
        /// square root brings that back to 2^16 on its own — the answer needs no
        /// shift. Nothing representable can overflow the intermediate.
        /// </remarks>
        public Fix64 Length()
        {
            var x = Fix64.Magnitude(X.RawValue);
            var y = Fix64.Magnitude(Y.RawValue);

            var sumOfSquares = UInt128Raw.Add(
                UInt128Raw.Multiply(x, x),
                UInt128Raw.Multiply(y, y));

            return Fix64.FromSignedMagnitude(
                false,
                UInt128Raw.FromUInt64(sumOfSquares.IntegerSquareRoot()),
                "vector length");
        }

        /// <summary>
        /// A unit vector in the same direction, or <see cref="Zero"/> if there
        /// is no direction to speak of.
        /// </summary>
        /// <remarks>
        /// Coincident bodies are ordinary in a collision solver, so the
        /// zero-length case returns zero rather than throwing. Both peers reach
        /// the same answer either way; a caller that needs a real direction
        /// there has to choose one itself.
        /// </remarks>
        public Fix64Vector2 Normalized()
        {
            var length = Length();

            return length == Fix64.Zero
                ? Zero
                : new Fix64Vector2(X / length, Y / length);
        }

        public bool Equals(Fix64Vector2 other)
        {
            return X == other.X && Y == other.Y;
        }

        public override bool Equals(object? obj)
        {
            return obj is Fix64Vector2 other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                return (X.GetHashCode() * 397) ^ Y.GetHashCode();
            }
        }

        public override string ToString()
        {
            return "(" + X + ", " + Y + ")";
        }
    }
}
