#nullable enable

using System;
using System.Collections.Generic;
using System.Reflection;
using Crossfire.Sim.FixedPoint;
using Crossfire.Sim.Simulation;
using NUnit.Framework;

namespace Crossfire.Sim.Tests.Determinism
{
    /// <summary>
    /// Proves that the state hash reads all of the state.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The desync harness can only catch a divergence in what
    /// <see cref="MatchStateHash"/> looks at. That makes the hash's coverage a
    /// silent dependency of the whole keystone, and silent dependencies are how
    /// a safety mechanism stops working without anybody noticing: add a field to
    /// a state struct next month, forget to hash it, and the harness reports
    /// green through a real desync in that field for as long as the project
    /// lasts. No poison from the divergence-catching family finds that — the
    /// comparator would be working perfectly, on incomplete evidence.
    /// </para>
    /// <para>
    /// So this walks every field of every state type by reflection, changes it,
    /// and requires the hash to notice. A field added without being hashed fails
    /// here on the commit that adds it, which is the only moment the fix is
    /// cheap.
    /// </para>
    /// <para>
    /// Fields that are genuinely determined by another hashed field are listed
    /// in <see cref="DerivedFields"/> — an explicit, reviewable exemption rather
    /// than an accident of what the walk happens to reach.
    /// </para>
    /// </remarks>
    [TestFixture]
    public sealed class StateHashCoverageTests
    {
        /// <summary>
        /// State that is a pure function of other hashed state, and so cannot
        /// diverge on its own.
        /// </summary>
        /// <remarks>
        /// A puck's outline is fixed by its shape: two peers that agree about
        /// <c>Shape</c> cannot disagree about the polygon, because both build it
        /// from the same table with the same integer arithmetic. The cached
        /// scalars derived from it — bounding radius, mass, moment of inertia —
        /// <em>are</em> hashed even though the same argument would exempt them,
        /// because they are cheap to include and a disagreement about them would
        /// otherwise surface only much later as drifting spin.
        /// </remarks>
        private static readonly HashSet<string> DerivedFields = new HashSet<string>(StringComparer.Ordinal)
        {
            "PuckState.Outline",
        };

        [Test]
        public void EveryFieldOfAPuckIsHashed()
        {
            AssertEveryFieldIsHashed(
                typeof(PuckState),
                state => state.Pucks[0],
                (state, value) => state.Pucks[0] = (PuckState)value);
        }

        [Test]
        public void EveryFieldOfAPlayerIsHashed()
        {
            AssertEveryFieldIsHashed(
                typeof(PlayerState),
                state => state.Players[0],
                (state, value) => state.Players[0] = (PlayerState)value);
        }

        [Test]
        public void EveryFieldOfAProjectileIsHashed()
        {
            AssertEveryFieldIsHashed(
                typeof(ProjectileState),
                state => state.Projectiles[0],
                (state, value) => state.Projectiles[0] = (ProjectileState)value,
                PrepareWithAProjectile);
        }

        /// <summary>
        /// The match-level state that is not inside one of the arrays.
        /// </summary>
        [Test]
        public void TheMatchLevelStateIsHashed()
        {
            var withoutTick = MatchState.CreateInitial();
            var withTick = MatchState.CreateInitial();
            new MatchSimulation(withTick).Advance(TickInput.Idle);

            Assert.That(
                MatchStateHash.Compute(withTick),
                Is.Not.EqualTo(MatchStateHash.Compute(withoutTick)),
                "the tick number is hashed");

            var settled = MatchState.CreateInitial();
            settled.SetOutcome(MatchOutcome.TopWins);

            Assert.That(
                MatchStateHash.Compute(settled),
                Is.Not.EqualTo(MatchStateHash.Compute(MatchState.CreateInitial())),
                "the outcome is hashed");

            var withBall = MatchState.CreateInitial();
            PrepareWithAProjectile(withBall);

            Assert.That(
                MatchStateHash.Compute(withBall),
                Is.Not.EqualTo(MatchStateHash.Compute(MatchState.CreateInitial())),
                "the number of balls in flight is hashed");
        }

        /// <summary>
        /// Balls beyond the live count must not reach the hash, or it would
        /// depend on the capacity of the array rather than the state of the
        /// match — and two peers could then disagree about nothing.
        /// </summary>
        [Test]
        public void SpentSlotsBeyondTheLiveCountAreNotHashed()
        {
            var state = MatchState.CreateInitial();
            PrepareWithAProjectile(state);

            var before = MatchStateHash.Compute(state);

            state.Projectiles[state.ProjectileCount] = new ProjectileState
            {
                Position = new Fix64Vector2(Fix64.FromInt(3), Fix64.FromInt(4)),
                Velocity = new Fix64Vector2(Fix64.One, Fix64.One),
                AgeTicks = 99,
                Bounces = 7,
            };

            Assert.That(MatchStateHash.Compute(state), Is.EqualTo(before));
        }

        private static void AssertEveryFieldIsHashed(
            Type stateType,
            Func<MatchState, object> read,
            Action<MatchState, object> write,
            Action<MatchState>? prepare = null)
        {
            var fields = stateType.GetFields(BindingFlags.Public | BindingFlags.Instance);

            Assert.That(fields.Length, Is.GreaterThan(0), "reflection found the type's fields");

            var checkedAny = false;

            foreach (var field in fields)
            {
                var qualifiedName = stateType.Name + "." + field.Name;

                if (DerivedFields.Contains(qualifiedName))
                {
                    continue;
                }

                var state = MatchState.CreateInitial();

                if (prepare != null)
                {
                    prepare(state);
                }

                var before = MatchStateHash.Compute(state);

                var boxed = read(state);
                var original = field.GetValue(boxed);
                var mutated = SomethingElse(field.FieldType, original);

                Assert.That(mutated, Is.Not.Null,
                    qualifiedName + " has type " + field.FieldType.Name
                    + ", which this test does not know how to vary. Teach it, or add "
                    + "the field to DerivedFields with a reason — do not leave it unchecked.");

                field.SetValue(boxed, mutated);
                write(state, boxed);

                Assert.That(
                    MatchStateHash.Compute(state),
                    Is.Not.EqualTo(before),
                    qualifiedName + " is part of the simulation state but does not reach "
                    + "MatchStateHash. Two peers could disagree about it and the desync "
                    + "harness would report green. Hash it, or exempt it explicitly.");

                checkedAny = true;
            }

            Assert.That(checkedAny, Is.True, "at least one field of " + stateType.Name + " was checked");
        }

        /// <summary>Any value of the same type that differs from the one given.</summary>
        private static object? SomethingElse(Type type, object? value)
        {
            if (type == typeof(Fix64))
            {
                return Fix64.FromRaw(((Fix64)value!).RawValue + 1L);
            }

            if (type == typeof(Fix64Vector2))
            {
                var vector = (Fix64Vector2)value!;
                return new Fix64Vector2(vector.X + Fix64.Epsilon, vector.Y);
            }

            if (type == typeof(bool))
            {
                return !(bool)value!;
            }

            if (type == typeof(int))
            {
                return (int)value! + 1;
            }

            if (type == typeof(long))
            {
                return (long)value! + 1L;
            }

            if (type.IsEnum)
            {
                var members = Enum.GetValues(type);

                foreach (var member in members)
                {
                    if (!Equals(member, value))
                    {
                        return member;
                    }
                }

                return null;
            }

            return null;
        }

        private static void PrepareWithAProjectile(MatchState state)
        {
            var simulation = new MatchSimulation(state);

            simulation.Advance(new TickInput(
                PlayerInput.Idle.WithFire(true),
                PlayerInput.Idle));

            Assert.That(state.ProjectileCount, Is.GreaterThan(0), "a ball reached the board");
        }
    }
}
