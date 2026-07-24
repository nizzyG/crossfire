#nullable enable

using Crossfire.Sim.FixedPoint;

namespace Crossfire.Sim.Simulation
{
    /// <summary>How a body came to rest against a wall.</summary>
    public readonly struct WallContact
    {
        public WallContact(Fix64Vector2 position, Fix64Vector2 velocity, bool struck)
        {
            Position = position;
            Velocity = velocity;
            Struck = struck;
        }

        public Fix64Vector2 Position { get; }

        public Fix64Vector2 Velocity { get; }

        /// <summary>Whether a wall was actually hit, rather than merely tested.</summary>
        public bool Struck { get; }
    }

    /// <summary>What a ball striking a puck did to both of them.</summary>
    public readonly struct PuckImpact
    {
        public PuckImpact(
            bool struck,
            Fix64Vector2 puckVelocity,
            Fix64 puckAngularVelocity,
            Fix64Vector2 projectilePosition,
            Fix64Vector2 projectileVelocity,
            Fix64Vector2 contact)
        {
            Struck = struck;
            PuckVelocity = puckVelocity;
            PuckAngularVelocity = puckAngularVelocity;
            ProjectilePosition = projectilePosition;
            ProjectileVelocity = projectileVelocity;
            Contact = contact;
        }

        public bool Struck { get; }

        public Fix64Vector2 PuckVelocity { get; }

        public Fix64 PuckAngularVelocity { get; }

        public Fix64Vector2 ProjectilePosition { get; }

        public Fix64Vector2 ProjectileVelocity { get; }

        public Fix64Vector2 Contact { get; }

        public static PuckImpact Miss
        {
            get
            {
                return new PuckImpact(
                    false,
                    Fix64Vector2.Zero,
                    Fix64.Zero,
                    Fix64Vector2.Zero,
                    Fix64Vector2.Zero,
                    Fix64Vector2.Zero);
            }
        }
    }

    /// <summary>
    /// Collision detection and response — the physics, hand-written, in integers.
    /// </summary>
    /// <remarks>
    /// No engine rigid bodies anywhere near this (ADR-0002). Every contact is
    /// found and resolved explicitly, because that is the only way both peers
    /// can be made to agree about it.
    /// </remarks>
    public static class Collisions
    {
        /// <summary>
        /// Pushes a body clear of any wall it has entered and reflects it off.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Every correction is measured against the position and velocity that
        /// came in, and the whole set is applied at the end. Resolving walls one
        /// at a time and feeding each result into the next would be the obvious
        /// way to write this, and it is wrong here: the answer would depend on
        /// the order the walls happen to be listed in, and the board's two
        /// halves are traversed in opposite order relative to their geometry. A
        /// body in the bottom-left corner would then come out somewhere its
        /// reflection in the top-right corner did not.
        /// </para>
        /// <para>
        /// That is a fairness bug rather than a desync — both peers would agree
        /// about the asymmetry perfectly — and it is the kind no determinism
        /// test can find. Accumulating instead makes the routine exactly
        /// symmetric under reflection through the centre, for every input, which
        /// is asserted rather than asserted-about.
        /// </para>
        /// <para>
        /// The cost is that a body in a corner is pushed out of both walls at
        /// once and so overshoots slightly into open board. It is a fraction of
        /// a puck radius, it is deterministic, and it resolves on the next tick.
        /// </para>
        /// </remarks>
        public static WallContact ResolveWall(
            Fix64Vector2 position,
            Fix64Vector2 velocity,
            Fix64 radius,
            Fix64 restitution)
        {
            var struck = false;
            var separation = Fix64Vector2.Zero;
            var reflection = Fix64Vector2.Zero;

            for (var index = 0; index < BoardGeometry.Outline.Length; index++)
            {
                var normal = BoardGeometry.InwardNormals[index];
                var depth = Fix64Vector2.Dot(position - BoardGeometry.Outline[index], normal);

                if (depth >= radius)
                {
                    continue;
                }

                struck = true;
                separation += normal * (radius - depth + SimulationSettings.WallSeparation);

                var closingSpeed = Fix64Vector2.Dot(velocity, normal);

                if (closingSpeed < Fix64.Zero)
                {
                    reflection -= normal * ((Fix64.One + restitution) * closingSpeed);
                }
            }

            return new WallContact(position + separation, velocity + reflection, struck);
        }

        /// <summary>
        /// Separates two balls that have run into each other and exchanges
        /// momentum between them.
        /// </summary>
        /// <returns>The closing speed, or zero if nothing happened.</returns>
        public static Fix64 ResolveProjectilePair(
            ref ProjectileState first,
            ref ProjectileState second,
            Fix64 radius,
            Fix64 inverseMass,
            Fix64 restitution)
        {
            if (!TrySeparate(
                ref first.Position,
                ref second.Position,
                radius + radius,
                out var normal))
            {
                return Fix64.Zero;
            }

            var closingSpeed = Fix64Vector2.Dot(second.Velocity - first.Velocity, normal);

            if (closingSpeed >= Fix64.Zero)
            {
                return Fix64.Zero;
            }

            // Equal masses, so the impulse divides evenly and the inverse-mass
            // sum is simply twice one of them.
            var impulse = normal
                * (-(Fix64.One + restitution) * closingSpeed / (inverseMass + inverseMass));

            first.Velocity -= impulse * inverseMass;
            second.Velocity += impulse * inverseMass;

            return -closingSpeed;
        }

        /// <summary>
        /// Separates two pucks and exchanges the component of motion along the
        /// line between them.
        /// </summary>
        /// <returns>The closing speed, or zero if nothing happened.</returns>
        public static Fix64 ResolvePuckPair(ref PuckState first, ref PuckState second)
        {
            if (!first.InPlay || !second.InPlay)
            {
                return Fix64.Zero;
            }

            if (!TrySeparate(
                ref first.Position,
                ref second.Position,
                first.BoundingRadius + second.BoundingRadius,
                out var normal))
            {
                return Fix64.Zero;
            }

            var closingSpeed = Fix64Vector2.Dot(second.Velocity - first.Velocity, normal);

            if (closingSpeed >= Fix64.Zero)
            {
                return Fix64.Zero;
            }

            // Equal masses and no restitution: the two simply swap the part of
            // their motion that lies along the contact.
            var exchange = normal * closingSpeed;
            first.Velocity += exchange;
            second.Velocity -= exchange;

            return -closingSpeed;
        }

        /// <summary>
        /// Pushes two overlapping bodies apart by equal amounts and reports the
        /// direction between them.
        /// </summary>
        /// <remarks>
        /// Shared by both pair collisions so that "overlapping" and "how far
        /// apart to put them" have one definition. Two bodies at very nearly
        /// the same place are left alone: the direction between them would be
        /// built from the last bit or two of each coordinate, and shoving them
        /// along it would be acting on noise.
        /// </remarks>
        private static bool TrySeparate(
            ref Fix64Vector2 firstPosition,
            ref Fix64Vector2 secondPosition,
            Fix64 minimumDistance,
            out Fix64Vector2 normal)
        {
            var offset = secondPosition - firstPosition;

            if (offset.LengthSquared() >= minimumDistance * minimumDistance)
            {
                normal = Fix64Vector2.Zero;
                return false;
            }

            if (!SimulationMath.TryDirection(offset, out normal, out var distance))
            {
                return false;
            }

            var correction = (minimumDistance - distance) / Fix64.FromInt(2);

            firstPosition -= normal * correction;
            secondPosition += normal * correction;

            return true;
        }

        /// <summary>
        /// A steel ball striking a puck — the collision the game is actually
        /// about.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Everything interesting in Crossfire comes out of this routine. A ball
        /// into the middle of a puck shoves it down the board; the same ball
        /// clipping a corner sets it spinning and barely moves it. That
        /// difference is what makes aim worth having, and it is produced here by
        /// splitting the ball's impulse between shove and spin according to how
        /// far off centre the contact landed.
        /// </para>
        /// <para>
        /// The work happens in the puck's own frame — the ball's position and
        /// direction are rotated back by the puck's angle — so the polygon can
        /// be treated as stationary. Note the asymmetry that follows: the ball
        /// feels the puck's shape, but the puck's spin does not drag the ball
        /// around with it. That is the prototype's model, and it is a
        /// simplification rather than an oversight; revisit it only if playtest
        /// says the pucks feel frictionless.
        /// </para>
        /// <para>
        /// Determinism is not the risk here — integers settle that. The risk is
        /// feel, in the handful of tuned constants this reads from
        /// <see cref="SimulationSettings"/>, which were fitted against float
        /// physics and are expected to move in playtest.
        /// </para>
        /// </remarks>
        public static PuckImpact ResolvePuckProjectile(
            in ProjectileState projectile,
            in PuckState puck,
            Fix64 projectileRadius,
            Fix64 projectileMass)
        {
            if (!SimulationMath.TryDirection(projectile.Velocity, out var travel, out var speed))
            {
                return PuckImpact.Miss;
            }

            // Broad phase: the bounding circles have to overlap at all.
            var reach = puck.BoundingRadius + projectileRadius;

            if (Fix64Vector2.DistanceSquared(projectile.Position, puck.Position) > reach * reach)
            {
                return PuckImpact.Miss;
            }

            var localPosition = SimulationMath.Rotate(projectile.Position - puck.Position, -puck.Angle);
            var nearest = Fix64Polygon.NearestPointOnPolygon(
                puck.Outline,
                localPosition,
                SimulationSettings.ContactEpsilonSquared);

            var inside = Fix64Polygon.Contains(puck.Outline, localPosition);

            if (!inside && nearest.Distance > projectileRadius)
            {
                return PuckImpact.Miss;
            }

            // How far off centre, measured across the ball's line of travel.
            var localTravel = SimulationMath.Rotate(travel, -puck.Angle);
            var sideAxis = new Fix64Vector2(-localTravel.Y, localTravel.X);
            var lateral = Fix64Vector2.Dot(localPosition, sideAxis);
            var support = Fix64Polygon.SupportExtent(
                puck.Outline,
                sideAxis,
                SimulationSettings.ContactEpsilon);

            var rimFactor = Fix64Math.Clamp(
                Fix64Math.Abs(lateral) / support,
                Fix64.Zero,
                Fix64.One);

            var lever = sideAxis * Fix64Math.Clamp(lateral, -support, support);

            // A hit close enough to dead centre has no lever arm to spin about.
            if (Fix64Math.Abs(lateral) <= projectileRadius * SimulationSettings.CentreHitDeadZone)
            {
                lever = Fix64Vector2.Zero;
            }

            var linearShare = Fix64Math.Lerp(
                SimulationSettings.CentreHitLinearShare,
                SimulationSettings.RimHitLinearShare,
                rimFactor);

            var impulse = travel
                * (speed * projectileMass * (Fix64.One + SimulationSettings.PuckImpactRestitution) * linearShare);

            var puckVelocity = puck.Velocity + (impulse / puck.Mass);

            var globalLever = SimulationMath.Rotate(lever, puck.Angle);

            var angularShare = Fix64Math.Lerp(
                SimulationSettings.CentreHitAngularShare,
                SimulationSettings.RimHitAngularShare,
                rimFactor);

            var puckAngularVelocity = puck.AngularVelocity
                + (Fix64Vector2.Cross(globalLever, impulse) * angularShare / puck.MomentOfInertia);

            // Which way the ball comes off. Buried inside with no lever arm, it
            // simply reverses; otherwise it reflects off the face it met, with
            // the normal flipped if the geometry handed back the far side.
            var surfaceNormal = SimulationMath.Rotate(nearest.Normal, puck.Angle);

            if (inside && lever == Fix64Vector2.Zero)
            {
                surfaceNormal = -travel;
            }
            else if (Fix64Vector2.Dot(projectile.Velocity, surfaceNormal) > Fix64.Zero)
            {
                surfaceNormal = -surfaceNormal;
            }

            var approach = Fix64Vector2.Dot(projectile.Velocity, surfaceNormal);

            var reflected = approach < Fix64.Zero
                ? (projectile.Velocity
                    - (surfaceNormal * ((Fix64.One + SimulationSettings.PuckImpactRestitution) * approach)))
                    * SimulationSettings.ProjectileGlanceRetention
                : -projectile.Velocity * SimulationSettings.ProjectileReboundRetention;

            return new PuckImpact(
                true,
                puckVelocity,
                puckAngularVelocity,
                projectile.Position
                    + (surfaceNormal * (projectileRadius + SimulationSettings.PuckSeparation)),
                reflected,
                puck.Position + globalLever);
        }
    }
}
