#nullable enable

using System.Collections.Generic;
using Crossfire.Sim.FixedPoint;

namespace Crossfire.Sim.Simulation
{
    /// <summary>
    /// The authoritative simulation: one tick in, one tick of consequences out.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is the whole of Crossfire as far as the network is concerned. Both
    /// peers construct it from the same initial state, feed it the same
    /// <see cref="TickInput"/> sequence, and must end up in states that agree
    /// field for field. Nothing here reads a clock, a random number, a hash
    /// ordering, or anything else that could differ between two machines: the
    /// only inputs are the ones named in the signature.
    /// </para>
    /// <para>
    /// The order of operations is itself part of the contract. Balls are
    /// resolved against each other before pucks, pucks against each other last,
    /// and every sweep runs over an array by ascending index. None of that is
    /// more physically correct than any other arrangement — it just has to be
    /// the same arrangement on both phones, so it is written down here rather
    /// than left to emerge.
    /// </para>
    /// </remarks>
    public sealed class MatchSimulation
    {
        /// <summary>How far in front of the muzzle a ball appears.</summary>
        /// <remarks>
        /// Far enough to clear the goal mouth the cannon fires through, so a
        /// fresh ball is not immediately shoved by the wall resolver.
        /// </remarks>
        private static readonly Fix64 MuzzleOffset = Fix64.FromFraction(6, 10);

        private static readonly Fix64 ProjectileInverseMass =
            Fix64.One / SimulationSettings.ProjectileMass;

        private readonly List<SimulationEvent> _events = new List<SimulationEvent>();

        public MatchSimulation(MatchState state)
        {
            State = state;
        }

        public MatchState State { get; }

        /// <summary>
        /// What happened during the most recent tick, in the order it happened.
        /// </summary>
        public IReadOnlyList<SimulationEvent> Events
        {
            get { return _events; }
        }

        public static MatchSimulation CreateInitial()
        {
            return new MatchSimulation(MatchState.CreateInitial());
        }

        /// <summary>Advances the match by exactly one tick.</summary>
        public void Advance(TickInput input)
        {
            _events.Clear();

            // A decided match is final. Not merely quiet — frozen, tick counter
            // included. The alternative is that two peers who stop receiving at
            // slightly different moments end up on different ticks, and since
            // the tick is part of the hashed state, they would then legitimately
            // disagree about it. A state where peers are *expected* to disagree
            // is poison for the one signal the whole project relies on being
            // unambiguous. There is also nothing left to simulate.
            if (State.Outcome != MatchOutcome.InProgress)
            {
                return;
            }

            if (!TryAbandon(input))
            {
                ApplyPlayerInput(PlayerSlot.Bottom, input.Bottom);
                ApplyPlayerInput(PlayerSlot.Top, input.Top);

                StepProjectiles();
                StepPucks();

                ResetRoundIfBoardIsEmpty();
            }

            State.AdvanceTick();
        }

        /// <summary>
        /// Ends the match if a player has left, before anything else happens on
        /// this tick.
        /// </summary>
        /// <remarks>
        /// <para>
        /// A quit arrives as tick-stamped intent like any other input, so both
        /// peers reach this on the same tick and end the match at the same
        /// moment without needing to agree about anything further. Nothing else
        /// runs on that tick: firing a last shot on the way out would be
        /// physics nobody is left to care about, and it is one more thing to
        /// keep identical for no gain.
        /// </para>
        /// <para>
        /// Both players quitting on the same tick is recorded as the bottom
        /// player's. The tie-break is arbitrary and has to be *something*; what
        /// matters is that it is the same something on both phones. Nothing
        /// competitive rests on it, because an abandonment names no winner.
        /// </para>
        /// </remarks>
        private bool TryAbandon(TickInput input)
        {
            PlayerSlot leaver;

            if (input.Bottom.Quit)
            {
                leaver = PlayerSlot.Bottom;
            }
            else if (input.Top.Quit)
            {
                leaver = PlayerSlot.Top;
            }
            else
            {
                return false;
            }

            State.SetOutcome(leaver == PlayerSlot.Bottom
                ? MatchOutcome.AbandonedByBottom
                : MatchOutcome.AbandonedByTop);

            _events.Add(SimulationEvent.ForPlayer(
                SimulationEventKind.MatchAbandoned,
                BoardGeometry.CannonPosition(leaver),
                leaver));

            return true;
        }

        // ── Input ───────────────────────────────────────────────────────────

        private void ApplyPlayerInput(PlayerSlot slot, PlayerInput input)
        {
            ref var player = ref State.Player(slot);

            player.AimRadians = Fix64Math.Clamp(
                input.AimRadians,
                -SimulationSettings.MaxAimRadians,
                SimulationSettings.MaxAimRadians);

            Reload(ref player, input.ReloadYield);

            if (player.FireCooldownTicks > 0)
            {
                player.FireCooldownTicks--;
            }

            if (input.Fire)
            {
                TryFire(slot, ref player);
            }
        }

        /// <summary>
        /// Scoops recovered balls back into the chamber.
        /// </summary>
        /// <remarks>
        /// The chamber never holds more than a full complement, so a reload
        /// cannot manufacture ammunition — it only moves what the board has
        /// already returned.
        /// </remarks>
        private static void Reload(ref PlayerState player, int requested)
        {
            if (requested <= 0 || player.Reserve <= 0)
            {
                return;
            }

            var room = SimulationSettings.StartingBalls - player.Magazine;

            if (room <= 0)
            {
                return;
            }

            var moved = requested;

            if (moved > player.Reserve)
            {
                moved = player.Reserve;
            }

            if (moved > room)
            {
                moved = room;
            }

            player.Reserve -= moved;
            player.Magazine += moved;
        }

        private void TryFire(PlayerSlot slot, ref PlayerState player)
        {
            if (player.FireCooldownTicks > 0 || player.Magazine <= 0)
            {
                return;
            }

            var direction = BoardGeometry.FireDirection(slot, player.AimRadians);

            var projectile = new ProjectileState
            {
                Position = BoardGeometry.CannonPosition(slot) + (direction * MuzzleOffset),
                Velocity = direction * SimulationSettings.ProjectileSpeed,
                FiredBy = slot,
                AgeTicks = 0,
                Bounces = 0,
            };

            if (!State.TryAddProjectile(projectile))
            {
                // The board is saturated. Holding the ball is the honest
                // outcome — spending it on a shot that never existed would put
                // the two peers' ammunition counts at the mercy of ordering.
                return;
            }

            player.Magazine--;
            player.FireCooldownTicks = SimulationSettings.FireIntervalTicks;
        }

        // ── Projectiles ─────────────────────────────────────────────────────

        private void StepProjectiles()
        {
            IntegrateProjectiles();
            ResolveProjectilePairs();
            SettleProjectiles();
        }

        private void IntegrateProjectiles()
        {
            for (var index = 0; index < State.ProjectileCount; index++)
            {
                ref var projectile = ref State.Projectiles[index];

                projectile.AgeTicks++;

                projectile.Velocity += DomeAcceleration(
                    projectile.Position,
                    SimulationSettings.ProjectileDomeAcceleration);

                projectile.Position += projectile.Velocity * SimulationSettings.SecondsPerTick;

                var speedIntoWall = projectile.Velocity.Length();

                var contact = Collisions.ResolveWall(
                    projectile.Position,
                    projectile.Velocity,
                    SimulationSettings.ProjectileRadius,
                    SimulationSettings.ProjectileRestitution);

                projectile.Position = contact.Position;
                projectile.Velocity = contact.Velocity;

                if (contact.Struck)
                {
                    projectile.Bounces++;
                    _events.Add(SimulationEvent.Impact(
                        SimulationEventKind.WallImpact,
                        projectile.Position,
                        speedIntoWall));
                }
            }
        }

        private void ResolveProjectilePairs()
        {
            for (var first = 0; first < State.ProjectileCount; first++)
            {
                for (var second = first + 1; second < State.ProjectileCount; second++)
                {
                    var speed = Collisions.ResolveProjectilePair(
                        ref State.Projectiles[first],
                        ref State.Projectiles[second],
                        SimulationSettings.ProjectileRadius,
                        ProjectileInverseMass,
                        SimulationSettings.ProjectilePairRestitution);

                    if (speed > Fix64.Zero)
                    {
                        _events.Add(SimulationEvent.Impact(
                            SimulationEventKind.ProjectilePairImpact,
                            State.Projectiles[first].Position,
                            speed));
                    }
                }
            }
        }

        /// <summary>
        /// Collects balls that have come to rest in a tray, resolves those that
        /// have found a puck, and retires the ones that are done.
        /// </summary>
        /// <remarks>
        /// Backwards, because removal swaps the last live ball down into the
        /// freed slot — going forwards would skip whichever ball moved.
        /// </remarks>
        private void SettleProjectiles()
        {
            for (var index = State.ProjectileCount - 1; index >= 0; index--)
            {
                if (TryCollect(index))
                {
                    continue;
                }

                ResolveProjectileAgainstPucks(index);

                if (TryCollect(index))
                {
                    continue;
                }

                if (IsSpent(State.Projectiles[index]))
                {
                    Collect(index, BoardGeometry.NearestEnd(State.Projectiles[index].Position));
                }
            }
        }

        private static bool IsSpent(in ProjectileState projectile)
        {
            if (projectile.AgeTicks >= SimulationSettings.ProjectileLifetimeTicks)
            {
                return true;
            }

            if (projectile.Bounces > SimulationSettings.ProjectileMaxBounces)
            {
                return true;
            }

            return projectile.AgeTicks >= SimulationSettings.ProjectileStallMinAgeTicks
                && projectile.Velocity.Length() <= SimulationSettings.ProjectileStallSpeed;
        }

        private bool TryCollect(int index)
        {
            ref var projectile = ref State.Projectiles[index];

            // A ball that has only just left the muzzle is still inside the
            // goal it was fired through.
            if (projectile.AgeTicks < SimulationSettings.BasinArmTicks)
            {
                return false;
            }

            var end = BoardGeometry.EndAt(projectile.Position);

            if (end == BoardEnd.None)
            {
                return false;
            }

            Collect(index, BoardGeometry.CollectorFor(end));
            return true;
        }

        private void Collect(int index, PlayerSlot collector)
        {
            var position = State.Projectiles[index].Position;

            State.Player(collector).Reserve++;
            State.RemoveProjectileAt(index);

            _events.Add(SimulationEvent.ForPlayer(
                SimulationEventKind.BallCollected,
                position,
                collector));
        }

        private void ResolveProjectileAgainstPucks(int index)
        {
            for (var puckIndex = 0; puckIndex < State.Pucks.Length; puckIndex++)
            {
                ref var puck = ref State.Pucks[puckIndex];

                if (!puck.InPlay)
                {
                    continue;
                }

                ref var projectile = ref State.Projectiles[index];
                var impactSpeed = projectile.Velocity.Length();

                var impact = Collisions.ResolvePuckProjectile(
                    in projectile,
                    in puck,
                    SimulationSettings.ProjectileRadius,
                    SimulationSettings.ProjectileMass);

                if (!impact.Struck)
                {
                    continue;
                }

                puck.Velocity = SimulationMath.LimitLength(
                    impact.PuckVelocity,
                    SimulationSettings.PuckMaxSpeed);

                puck.AngularVelocity = Fix64Math.Clamp(
                    impact.PuckAngularVelocity,
                    -SimulationSettings.PuckMaxAngularSpeed,
                    SimulationSettings.PuckMaxAngularSpeed);

                projectile.Position = impact.ProjectilePosition;
                projectile.Velocity = impact.ProjectileVelocity;
                projectile.Bounces++;

                _events.Add(SimulationEvent.PuckImpact(
                    SimulationEventKind.PuckImpact,
                    impact.Contact,
                    impactSpeed,
                    puck.Shape));

                // One puck per ball per tick: a ball wedged between both pucks
                // would otherwise be resolved twice from the same position.
                return;
            }
        }

        // ── Pucks ───────────────────────────────────────────────────────────

        private void StepPucks()
        {
            for (var index = 0; index < State.Pucks.Length; index++)
            {
                ref var puck = ref State.Pucks[index];

                if (!puck.InPlay)
                {
                    continue;
                }

                IntegratePuck(ref puck);

                if (TryScore(ref puck))
                {
                    continue;
                }

                ResolvePuckWall(ref puck);
            }

            for (var first = 0; first < State.Pucks.Length; first++)
            {
                for (var second = first + 1; second < State.Pucks.Length; second++)
                {
                    var speed = Collisions.ResolvePuckPair(
                        ref State.Pucks[first],
                        ref State.Pucks[second]);

                    if (speed > Fix64.Zero)
                    {
                        _events.Add(SimulationEvent.PuckImpact(
                            SimulationEventKind.PuckPairImpact,
                            State.Pucks[first].Position,
                            speed,
                            State.Pucks[first].Shape));
                    }
                }
            }
        }

        private static void IntegratePuck(ref PuckState puck)
        {
            puck.Velocity = SimulationMath.MoveTowardZero(
                puck.Velocity,
                SimulationSettings.PuckFriction * SimulationSettings.SecondsPerTick);

            puck.Velocity += DomeAcceleration(
                puck.Position,
                SimulationSettings.PuckDomeAcceleration);

            puck.Velocity = SimulationMath.LimitLength(
                puck.Velocity,
                SimulationSettings.PuckMaxSpeed);

            puck.AngularVelocity = SimulationMath.MoveToward(
                puck.AngularVelocity,
                Fix64.Zero,
                SimulationSettings.PuckAngularFriction * SimulationSettings.SecondsPerTick);

            puck.AngularVelocity = Fix64Math.Clamp(
                puck.AngularVelocity,
                -SimulationSettings.PuckMaxAngularSpeed,
                SimulationSettings.PuckMaxAngularSpeed);

            puck.Position += puck.Velocity * SimulationSettings.SecondsPerTick;

            puck.Angle = SimulationMath.WrapAngle(
                puck.Angle + (puck.AngularVelocity * SimulationSettings.SecondsPerTick));
        }

        private bool TryScore(ref PuckState puck)
        {
            var end = BoardGeometry.EndAt(puck.Position);

            if (end == BoardEnd.None)
            {
                return false;
            }

            var scorer = BoardGeometry.ScorerFor(end);

            puck.InPlay = false;
            puck.ScoredFor = scorer;
            puck.Velocity = Fix64Vector2.Zero;
            puck.AngularVelocity = Fix64.Zero;

            ref var player = ref State.Player(scorer);
            player.Score++;

            _events.Add(SimulationEvent.Goal(puck.Position, scorer, puck.Shape));

            if (player.Score >= SimulationSettings.GoalsToWin)
            {
                State.SetOutcome(
                    scorer == PlayerSlot.Bottom ? MatchOutcome.BottomWins : MatchOutcome.TopWins);

                _events.Add(SimulationEvent.ForPlayer(
                    SimulationEventKind.MatchComplete,
                    puck.Position,
                    scorer));
            }

            return true;
        }

        private void ResolvePuckWall(ref PuckState puck)
        {
            var speedIntoWall = puck.Velocity.Length();

            var contact = Collisions.ResolveWall(
                puck.Position,
                puck.Velocity,
                puck.BoundingRadius,
                SimulationSettings.PuckWallRestitution);

            puck.Position = contact.Position;
            puck.Velocity = contact.Velocity;

            if (!contact.Struck)
            {
                return;
            }

            puck.AngularVelocity *= SimulationSettings.PuckWallSpinRetention;

            _events.Add(SimulationEvent.PuckImpact(
                SimulationEventKind.PuckWallImpact,
                puck.Position,
                speedIntoWall,
                puck.Shape));
        }

        /// <summary>
        /// Puts both pucks back once neither is left on the board.
        /// </summary>
        /// <remarks>
        /// Necessary rather than decorative: there are two pucks and three goals
        /// to win, so without a fresh round a match would run out of things to
        /// score with before anyone could win. The tabletop has a player simply
        /// place them back on the crown.
        /// </remarks>
        private void ResetRoundIfBoardIsEmpty()
        {
            if (State.Outcome != MatchOutcome.InProgress)
            {
                return;
            }

            for (var index = 0; index < State.Pucks.Length; index++)
            {
                if (State.Pucks[index].InPlay)
                {
                    return;
                }
            }

            for (var index = 0; index < State.Pucks.Length; index++)
            {
                State.Pucks[index] = PuckState.Spawn(State.Pucks[index].Shape);
            }
        }

        /// <summary>
        /// The board's crown pushing a body toward the rim.
        /// </summary>
        /// <remarks>
        /// Zero at the exact centre, where there is no downhill direction to
        /// pick and the normalisation would be reading noise.
        /// </remarks>
        private static Fix64Vector2 DomeAcceleration(Fix64Vector2 position, Fix64 acceleration)
        {
            if (acceleration <= Fix64.Zero)
            {
                return Fix64Vector2.Zero;
            }

            if (!SimulationMath.TryDirection(position, out var outward, out _))
            {
                return Fix64Vector2.Zero;
            }

            return outward * (acceleration * SimulationSettings.SecondsPerTick);
        }
    }
}
