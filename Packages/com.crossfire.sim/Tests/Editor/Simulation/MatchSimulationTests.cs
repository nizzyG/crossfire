#nullable enable

using Crossfire.Sim.FixedPoint;
using Crossfire.Sim.Simulation;
using NUnit.Framework;

namespace Crossfire.Sim.Tests.Simulation
{
    [TestFixture]
    public sealed class MatchSimulationTests
    {
        [Test]
        public void TheOpeningPositionIsTheCanonicalOne()
        {
            var state = MatchState.CreateInitial();

            Assert.That(state.Tick, Is.EqualTo(0L));
            Assert.That(state.Outcome, Is.EqualTo(MatchOutcome.InProgress));
            Assert.That(state.ProjectileCount, Is.EqualTo(0));

            Assert.That(state.Pucks.Length, Is.EqualTo(2));
            Assert.That(state.Pucks[0].Shape, Is.EqualTo(PuckShape.Triangle));
            Assert.That(state.Pucks[1].Shape, Is.EqualTo(PuckShape.Star));
            Assert.That(state.Pucks[0].InPlay, Is.True);
            Assert.That(state.Pucks[1].InPlay, Is.True);

            foreach (var slot in new[] { PlayerSlot.Bottom, PlayerSlot.Top })
            {
                // Canon: forty steel balls in the box, twenty each.
                Assert.That(state.Player(slot).Magazine, Is.EqualTo(20), slot + " magazine");
                Assert.That(state.Player(slot).Reserve, Is.EqualTo(0), slot + " reserve");
                Assert.That(state.Player(slot).Score, Is.EqualTo(0), slot + " score");
            }
        }

        [Test]
        public void FiringSpendsABallAndPutsOneOnTheBoard()
        {
            var simulation = MatchSimulation.CreateInitial();

            simulation.Advance(Fire(PlayerSlot.Bottom));

            Assert.That(simulation.State.ProjectileCount, Is.EqualTo(1));
            Assert.That(simulation.State.Player(PlayerSlot.Bottom).Magazine, Is.EqualTo(19));
            Assert.That(simulation.State.Projectile(0).FiredBy, Is.EqualTo(PlayerSlot.Bottom));

            // And it is heading up the board, away from the player who fired.
            Assert.That(simulation.State.Projectile(0).Velocity.Y, Is.GreaterThan(Fix64.Zero));
        }

        [Test]
        public void TheCannonHasAMechanicalRateOfFire()
        {
            var simulation = MatchSimulation.CreateInitial();

            for (var tick = 0; tick < SimulationSettings.FireIntervalTicks; tick++)
            {
                simulation.Advance(Fire(PlayerSlot.Bottom));
            }

            Assert.That(
                simulation.State.ProjectileCount,
                Is.EqualTo(1),
                "holding the trigger does not empty the chamber instantly");

            simulation.Advance(Fire(PlayerSlot.Bottom));

            Assert.That(simulation.State.ProjectileCount, Is.EqualTo(2));
        }

        /// <summary>
        /// Spec story 12: the dry state has to be reachable, or the ammunition
        /// economy is decoration.
        /// </summary>
        [Test]
        public void APlayerCanFireThemselvesDry()
        {
            var simulation = MatchSimulation.CreateInitial();

            for (var tick = 0; tick < 4000; tick++)
            {
                simulation.Advance(Fire(PlayerSlot.Bottom));

                if (simulation.State.Player(PlayerSlot.Bottom).Magazine == 0)
                {
                    break;
                }
            }

            Assert.That(simulation.State.Player(PlayerSlot.Bottom).Magazine, Is.EqualTo(0));

            var beforeTheClick = simulation.State.ProjectileCount;
            simulation.Advance(Fire(PlayerSlot.Bottom));

            Assert.That(
                simulation.State.ProjectileCount,
                Is.LessThanOrEqualTo(beforeTheClick),
                "an empty chamber fires nothing");
        }

        /// <summary>
        /// Spec story 9: the board sends spent balls back to the player they
        /// belong to, where they wait to be scooped up.
        /// </summary>
        [Test]
        public void SpentBallsComeBackToATrayAndWaitThere()
        {
            var simulation = MatchSimulation.CreateInitial();
            simulation.Advance(Fire(PlayerSlot.Bottom));

            for (var tick = 0; tick < SimulationSettings.ProjectileLifetimeTicks + 10; tick++)
            {
                simulation.Advance(TickInput.Idle);

                if (simulation.State.ProjectileCount == 0)
                {
                    break;
                }
            }

            Assert.That(simulation.State.ProjectileCount, Is.EqualTo(0), "the ball left play");

            var recovered = simulation.State.Player(PlayerSlot.Bottom).Reserve
                + simulation.State.Player(PlayerSlot.Top).Reserve;

            Assert.That(recovered, Is.EqualTo(1), "and turned up in somebody's tray");
        }

        /// <summary>
        /// Note whose tray fills. The rulebook is explicit — "reload only the
        /// balls that come back to your side" — so a tray is fed by whatever
        /// arrives at that end of the board, not by who fired it. The top player
        /// shooting down the board is what stocks the bottom player's tray, and
        /// that mutual supply is the ammunition economy.
        /// </summary>
        [Test]
        public void ReloadingMovesRecoveredBallsBackIntoTheChamber()
        {
            var simulation = MatchSimulation.CreateInitial();

            // Spend some of our own chamber first — a full one has no room to
            // scoop into, which is the bottleneck working as intended.
            // Meanwhile the opponent shoots this way, and those are the balls
            // that end up in our tray.
            for (var shot = 0; shot < 3; shot++)
            {
                simulation.Advance(new TickInput(
                    PlayerInput.Idle.WithFire(true),
                    PlayerInput.Idle.WithFire(true)));

                for (var tick = 0; tick < SimulationSettings.FireIntervalTicks; tick++)
                {
                    simulation.Advance(TickInput.Idle);
                }
            }

            for (var tick = 0; tick < SimulationSettings.ProjectileLifetimeTicks + 10; tick++)
            {
                simulation.Advance(TickInput.Idle);
            }

            var reserveBefore = simulation.State.Player(PlayerSlot.Bottom).Reserve;
            var magazineBefore = simulation.State.Player(PlayerSlot.Bottom).Magazine;

            Assert.That(reserveBefore, Is.GreaterThan(0), "something came back to reload");

            simulation.Advance(new TickInput(
                PlayerInput.Idle.WithReload(2),
                PlayerInput.Idle));

            Assert.That(simulation.State.Player(PlayerSlot.Bottom).Magazine,
                Is.EqualTo(magazineBefore + 2));
            Assert.That(simulation.State.Player(PlayerSlot.Bottom).Reserve,
                Is.EqualTo(reserveBefore - 2));
        }

        [Test]
        public void ReloadingCannotManufactureAmmunition()
        {
            var simulation = MatchSimulation.CreateInitial();

            simulation.Advance(new TickInput(
                PlayerInput.Idle.WithReload(99),
                PlayerInput.Idle));

            Assert.That(simulation.State.Player(PlayerSlot.Bottom).Magazine, Is.EqualTo(20),
                "an empty tray reloads nothing");
            Assert.That(simulation.State.Player(PlayerSlot.Bottom).Reserve, Is.EqualTo(0));
        }

        [Test]
        public void TheCannonCannotSwingBeyondItsLimit()
        {
            var simulation = MatchSimulation.CreateInitial();

            simulation.Advance(new TickInput(
                PlayerInput.Idle.WithAim(Fix64.FromInt(3)),
                PlayerInput.Idle.WithAim(Fix64.FromInt(-3))));

            Assert.That(simulation.State.Player(PlayerSlot.Bottom).AimRadians,
                Is.EqualTo(SimulationSettings.MaxAimRadians));
            Assert.That(simulation.State.Player(PlayerSlot.Top).AimRadians,
                Is.EqualTo(-SimulationSettings.MaxAimRadians));
        }

        [Test]
        public void APuckDrivenIntoTheFarGoalScoresForThePlayerWhoDroveIt()
        {
            var simulation = MatchSimulation.CreateInitial();

            DrivePuckIntoGoal(simulation, puckIndex: 0, PlayerSlot.Bottom);

            Assert.That(simulation.State.Player(PlayerSlot.Bottom).Score, Is.EqualTo(1));
            Assert.That(simulation.State.Player(PlayerSlot.Top).Score, Is.EqualTo(0));
            Assert.That(simulation.State.Pucks[0].InPlay, Is.False, "removed from play");
            Assert.That(simulation.State.Pucks[0].ScoredFor, Is.EqualTo(PlayerSlot.Bottom));
        }

        [Test]
        public void ClearingTheBoardBringsBothPucksBack()
        {
            var simulation = MatchSimulation.CreateInitial();

            DrivePuckIntoGoal(simulation, puckIndex: 0, PlayerSlot.Bottom);
            Assert.That(simulation.State.Pucks[1].InPlay, Is.True, "the other is still out there");

            DrivePuckIntoGoal(simulation, puckIndex: 1, PlayerSlot.Top);

            Assert.That(simulation.State.Pucks[0].InPlay, Is.True, "a fresh round");
            Assert.That(simulation.State.Pucks[1].InPlay, Is.True);
            Assert.That(simulation.State.Pucks[0].Position,
                Is.EqualTo(PuckShapes.SpawnPosition(PuckShape.Triangle)));
            Assert.That(simulation.State.Player(PlayerSlot.Bottom).Score, Is.EqualTo(1),
                "scores carry across rounds");
        }

        /// <summary>
        /// Spec story 3, and the only win condition there is (ADR-0001): the
        /// match ends the instant somebody's third goal lands.
        /// </summary>
        [Test]
        public void TheMatchEndsFlatOnTheThirdGoal()
        {
            var simulation = MatchSimulation.CreateInitial();

            for (var goal = 0; goal < 3; goal++)
            {
                Assert.That(simulation.State.Outcome, Is.EqualTo(MatchOutcome.InProgress),
                    "still playing before goal " + (goal + 1));

                DrivePuckIntoGoal(simulation, puckIndex: goal % 2, PlayerSlot.Bottom);
            }

            Assert.That(simulation.State.Outcome, Is.EqualTo(MatchOutcome.BottomWins));
            Assert.That(simulation.State.Player(PlayerSlot.Bottom).Score, Is.EqualTo(3));
        }

        /// <summary>
        /// A decided match is frozen, tick counter included.
        /// </summary>
        /// <remarks>
        /// The alternative — carrying on ticking quietly — sounds harmless and
        /// is not. Two peers stop receiving at slightly different moments, so
        /// they would land on different ticks; the tick is hashed; and they
        /// would then disagree about state with nothing wrong. A state where
        /// peers are *expected* to disagree makes the desync signal ambiguous,
        /// and that signal is the one thing in this project that has to mean
        /// exactly one thing.
        /// </remarks>
        [Test]
        public void AFinishedMatchIsCompletelyFrozen()
        {
            var simulation = MatchSimulation.CreateInitial();

            for (var goal = 0; goal < 3; goal++)
            {
                DrivePuckIntoGoal(simulation, puckIndex: goal % 2, PlayerSlot.Bottom);
            }

            var settled = MatchStateHash.Compute(simulation.State);

            simulation.Advance(Fire(PlayerSlot.Top));
            simulation.Advance(Fire(PlayerSlot.Top));

            Assert.That(
                MatchStateHash.Compute(simulation.State),
                Is.EqualTo(settled),
                "not one field moved, so two peers that stop at different moments "
                + "still hold identical state");

            Assert.That(simulation.State.Player(PlayerSlot.Top).Magazine, Is.EqualTo(20));
            Assert.That(simulation.State.ProjectileCount, Is.EqualTo(0));
            Assert.That(simulation.Events, Is.Empty);
        }

        [Test]
        public void PucksSettleRatherThanDriftingForever()
        {
            var simulation = MatchSimulation.CreateInitial();

            // Shove a puck and let friction do its work.
            simulation.State.Pucks[0].Velocity = new Fix64Vector2(Fix64.One, Fix64.FromInt(2));

            for (var tick = 0; tick < 600; tick++)
            {
                simulation.Advance(TickInput.Idle);
            }

            var puck = simulation.State.Pucks[0];

            if (puck.InPlay)
            {
                Assert.That(
                    puck.Velocity.Length(),
                    Is.LessThanOrEqualTo(SimulationSettings.PuckMaxSpeed),
                    "never accelerates without bound");

                Assert.That(
                    BoardGeometry.Contains(puck.Position, Fix64.Zero),
                    Is.True,
                    "and never escapes the board");
            }
        }

        [Test]
        public void NothingEverLeavesTheBoard()
        {
            var simulation = MatchSimulation.CreateInitial();
            var sampler = new Tests.FixedPoint.DeterministicSampler(0xB5026F5B6C078965UL);

            for (var tick = 0; tick < 2000; tick++)
            {
                var aim = Fix64.FromRaw(sampler.NextSigned(17));

                simulation.Advance(new TickInput(
                    new PlayerInput(aim, true, 3),
                    new PlayerInput(-aim, true, 3)));

                for (var index = 0; index < simulation.State.ProjectileCount; index++)
                {
                    var projectile = simulation.State.Projectile(index);

                    Assert.That(
                        BoardGeometry.Contains(projectile.Position, Fix64.Zero),
                        Is.True,
                        "ball " + index + " escaped on tick " + tick
                            + " at " + projectile.Position);
                }
            }
        }

        private static TickInput Fire(PlayerSlot slot)
        {
            var firing = PlayerInput.Idle.WithFire(true);

            return slot == PlayerSlot.Bottom
                ? new TickInput(firing, PlayerInput.Idle)
                : new TickInput(PlayerInput.Idle, firing);
        }

        /// <summary>
        /// Places a puck just short of a goal and lets the simulation carry it
        /// in, so the scoring path under test is the real one.
        /// </summary>
        /// <remarks>
        /// Arrival is detected by the score going up, not by the puck leaving
        /// play. Scoring the last puck on the board starts a fresh round in the
        /// same tick, so by the time control returns the puck is back and in
        /// play again — watching for that would miss every second goal.
        /// </remarks>
        private static void DrivePuckIntoGoal(
            MatchSimulation simulation,
            int puckIndex,
            PlayerSlot scorer)
        {
            var towardTop = scorer == PlayerSlot.Bottom;
            var speed = towardTop ? Fix64.FromInt(6) : Fix64.FromInt(-6);
            var scoreBefore = simulation.State.Player(scorer).Score;

            simulation.State.Pucks[puckIndex].Position = new Fix64Vector2(
                Fix64.Zero,
                towardTop ? Fix64.FromInt(12) : Fix64.FromInt(-12));

            simulation.State.Pucks[puckIndex].Velocity = new Fix64Vector2(Fix64.Zero, speed);

            for (var tick = 0; tick < 120; tick++)
            {
                simulation.Advance(TickInput.Idle);

                if (simulation.State.Player(scorer).Score > scoreBefore)
                {
                    return;
                }
            }

            Assert.Fail("the puck never reached the goal");
        }
    }
}
