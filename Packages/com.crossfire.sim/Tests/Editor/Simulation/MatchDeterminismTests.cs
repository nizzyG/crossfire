#nullable enable

using Crossfire.Sim.FixedPoint;
using Crossfire.Sim.Simulation;
using Crossfire.Sim.Tests.FixedPoint;
using NUnit.Framework;

namespace Crossfire.Sim.Tests.Simulation
{
    /// <summary>
    /// The properties the desync harness is blind to.
    /// </summary>
    /// <remarks>
    /// Agreement between two runs is the keystone's job and lives in
    /// <c>DesyncHarnessTests</c>. What is left here is everything a green
    /// keystone would not tell you: that the simulation is fair, that a state
    /// can be branched, that the recording it replays is worth replaying. Two
    /// runs can agree perfectly about an unfair board — Ticket 2 shipped exactly
    /// that for an afternoon — so these are complementary to the harness, not
    /// redundant with it.
    /// </remarks>
    [TestFixture]
    public sealed class MatchDeterminismTests
    {
        /// <summary>
        /// The recording the keystone replays has to be worth replaying: a tape
        /// where nothing happens would satisfy the harness while proving nothing.
        /// The ammunition count is the sharpest single check that the match was
        /// coherent throughout — forty steel balls went in and forty are still
        /// accounted for, wherever they ended up.
        /// </summary>
        [Test]
        public void TheScriptedMatchIsActuallyEventful()
        {
            var state = ScriptedMatch.PlayToEnd();

            var goals = state.Player(PlayerSlot.Bottom).Score
                + state.Player(PlayerSlot.Top).Score;

            Assert.That(goals, Is.GreaterThan(0), "somebody scored");

            var ballsHeld = state.Player(PlayerSlot.Bottom).Magazine
                + state.Player(PlayerSlot.Bottom).Reserve
                + state.Player(PlayerSlot.Top).Magazine
                + state.Player(PlayerSlot.Top).Reserve;

            Assert.That(
                ballsHeld + state.ProjectileCount,
                Is.EqualTo(2 * SimulationSettings.StartingBalls),
                "and no steel ball was created or destroyed along the way");
        }

        /// <summary>
        /// Cloning has to produce a state that can be advanced without touching
        /// the original — the property rollback and speculative execution will
        /// need from Ticket 4 onward.
        /// </summary>
        [Test]
        public void ACloneIsIndependentAndIdentical()
        {
            var original = MatchSimulation.CreateInitial();
            var sampler = new DeterministicSampler(0x243F6A8885A308D3UL);

            for (var tick = 0; tick < 200; tick++)
            {
                original.Advance(new TickInput(
                    new PlayerInput(Fix64.FromRaw(sampler.NextSigned(16)), true, 1),
                    new PlayerInput(Fix64.FromRaw(sampler.NextSigned(16)), true, 1)));
            }

            var branch = new MatchSimulation(original.State.Clone());
            var beforeBranching = MatchStateHash.Compute(original.State);

            Assert.That(MatchStateHash.Compute(branch.State), Is.EqualTo(beforeBranching));

            for (var tick = 0; tick < 100; tick++)
            {
                branch.Advance(new TickInput(
                    PlayerInput.Idle.WithFire(true),
                    PlayerInput.Idle));
            }

            Assert.That(
                MatchStateHash.Compute(original.State),
                Is.EqualTo(beforeBranching),
                "advancing the copy left the original alone");

            Assert.That(
                MatchStateHash.Compute(branch.State),
                Is.Not.EqualTo(beforeBranching),
                "and the copy actually moved");
        }

        /// <summary>
        /// The fairness property. Crossfire's board is mirror-symmetric, so a
        /// body reflected through the centre must behave exactly like its
        /// reflection — not nearly, exactly. If it did not, one player would be
        /// playing a subtly easier board and no determinism test would ever
        /// notice, because both peers would agree about the unfairness.
        /// </summary>
        [Test]
        public void WallPhysicsIsExactlyMirrorSymmetric()
        {
            var sampler = new DeterministicSampler(0x452821E638D01377UL);

            for (var iteration = 0; iteration < 4096; iteration++)
            {
                var position = new Fix64Vector2(
                    Fix64.FromRaw(sampler.NextSigned(19)),
                    Fix64.FromRaw(sampler.NextSigned(21)));

                var velocity = new Fix64Vector2(
                    Fix64.FromRaw(sampler.NextSigned(19)),
                    Fix64.FromRaw(sampler.NextSigned(19)));

                var direct = Collisions.ResolveWall(
                    position,
                    velocity,
                    SimulationSettings.ProjectileRadius,
                    SimulationSettings.ProjectileRestitution);

                var mirrored = Collisions.ResolveWall(
                    -position,
                    -velocity,
                    SimulationSettings.ProjectileRadius,
                    SimulationSettings.ProjectileRestitution);

                Assert.That(mirrored.Position, Is.EqualTo(-direct.Position), "position");
                Assert.That(mirrored.Velocity, Is.EqualTo(-direct.Velocity), "velocity");
                Assert.That(mirrored.Struck, Is.EqualTo(direct.Struck), "contact");
            }
        }

        /// <summary>
        /// The fairness property for the collision that decides the game.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Translation invariance, not mirror symmetry, and the distinction is
        /// worth stating. The impact routine never reads an absolute position —
        /// it works entirely in the offset between the two bodies and adds the
        /// results back on at the end — so moving a whole configuration
        /// anywhere on the board must move its outcome by exactly the same
        /// amount and change nothing else. That is what says a puck struck near
        /// one goal behaves identically to the same puck struck near the other,
        /// which is the fairness claim that matters here.
        /// </para>
        /// <para>
        /// Reflecting the configuration through the centre is <em>not</em>
        /// asserted, because it cannot hold to the bit: the reflection turns the
        /// puck by half a turn, that rotation goes through the trigonometry
        /// table, and <c>Cos(angle + pi)</c> is within a step of
        /// <c>-Cos(angle)</c> rather than exactly it. Nothing depends on it —
        /// the board's symmetry is carried by the geometry and the wall
        /// response, both of which are exact and both of which are asserted
        /// above.
        /// </para>
        /// </remarks>
        [Test]
        public void PuckImpactsAreExactlyTranslationInvariant()
        {
            var sampler = new DeterministicSampler(0xBE5466CF34E90C6CUL);
            var struckAtLeastOnce = false;

            for (var iteration = 0; iteration < 4096; iteration++)
            {
                var puck = PuckState.Spawn(
                    (iteration & 1) == 0 ? PuckShape.Triangle : PuckShape.Star);

                puck.Position = new Fix64Vector2(
                    Fix64.FromRaw(sampler.NextSigned(17)),
                    Fix64.FromRaw(sampler.NextSigned(17)));

                puck.Velocity = new Fix64Vector2(
                    Fix64.FromRaw(sampler.NextSigned(17)),
                    Fix64.FromRaw(sampler.NextSigned(17)));

                puck.Angle = Fix64.FromRaw(sampler.NextSigned(18));
                puck.AngularVelocity = Fix64.FromRaw(sampler.NextSigned(18));

                // Aim the ball somewhere near the puck so hits actually happen.
                var offset = new Fix64Vector2(
                    Fix64.FromRaw(sampler.NextSigned(15)),
                    Fix64.FromRaw(sampler.NextSigned(15)));

                var projectile = new ProjectileState
                {
                    Position = puck.Position + offset,
                    Velocity = new Fix64Vector2(
                        Fix64.FromRaw(sampler.NextSigned(19)),
                        Fix64.FromRaw(sampler.NextSigned(19))),
                    FiredBy = PlayerSlot.Bottom,
                };

                // Carry the whole configuration somewhere else on the board.
                var shift = new Fix64Vector2(
                    Fix64.FromRaw(sampler.NextSigned(18)),
                    Fix64.FromRaw(sampler.NextSigned(18)));

                var shiftedPuck = puck;
                shiftedPuck.Position = puck.Position + shift;

                var shiftedProjectile = projectile;
                shiftedProjectile.Position = projectile.Position + shift;

                var direct = Collisions.ResolvePuckProjectile(
                    in projectile,
                    in puck,
                    SimulationSettings.ProjectileRadius,
                    SimulationSettings.ProjectileMass);

                var shifted = Collisions.ResolvePuckProjectile(
                    in shiftedProjectile,
                    in shiftedPuck,
                    SimulationSettings.ProjectileRadius,
                    SimulationSettings.ProjectileMass);

                Assert.That(shifted.Struck, Is.EqualTo(direct.Struck), "contact");

                if (!direct.Struck)
                {
                    continue;
                }

                struckAtLeastOnce = true;

                Assert.That(shifted.PuckVelocity, Is.EqualTo(direct.PuckVelocity), "puck velocity");
                Assert.That(shifted.ProjectileVelocity, Is.EqualTo(direct.ProjectileVelocity), "ball velocity");
                Assert.That(shifted.PuckAngularVelocity, Is.EqualTo(direct.PuckAngularVelocity), "spin");

                Assert.That(shifted.ProjectilePosition,
                    Is.EqualTo(direct.ProjectilePosition + shift), "ball position");
                Assert.That(shifted.Contact, Is.EqualTo(direct.Contact + shift), "contact point");
            }

            Assert.That(struckAtLeastOnce, Is.True, "the sweep produced real impacts");
        }
    }
}
