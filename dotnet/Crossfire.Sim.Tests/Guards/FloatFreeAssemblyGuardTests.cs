#nullable enable

using System;
using System.Linq;
using Crossfire.Sim.FixedPoint;
using Crossfire.Sim.Tests.Guards.Poison;
using NUnit.Framework;

namespace Crossfire.Sim.Tests.Guards
{
    /// <summary>
    /// The continuous-integration gate that keeps the fixed-point module free of
    /// floating-point arithmetic, and the proof that the gate is closed.
    /// </summary>
    [TestFixture]
    public sealed class FloatFreeAssemblyGuardTests
    {
        /// <summary>
        /// The whole simulation, not just the fixed-point module.
        /// </summary>
        /// <remarks>
        /// Ticket 1 scoped this to <c>Crossfire.Sim.FixedPoint</c> because that
        /// was all there was. Widening it before Ticket 2 writes its first
        /// simulation type means every one of them is policed from the moment it
        /// exists — a float that never compiles is cheaper than a float found
        /// later by bisecting a hash mismatch.
        /// </remarks>
        private const string GuardedNamespace = "Crossfire.Sim";

        private const string PoisonedNamespace = "Crossfire.Sim.Tests.Guards.Poison";

        /// <summary>
        /// The check ADR-0002 calls non-negotiable. If this goes red, something
        /// in the deterministic path is computing in floating-point and the two
        /// platforms have stopped being obliged to agree.
        /// </summary>
        [Test]
        public void TheFixedPointModuleIsFreeOfFloatingPoint()
        {
            var violations = FloatFreeAssemblyGuard.FindViolations(
                typeof(Fix64).Assembly.Location,
                GuardedNamespace);

            Assert.That(
                violations,
                Is.Empty,
                "Floating-point reached the fixed-point module:" + Environment.NewLine
                + string.Join(Environment.NewLine, violations));
        }

        /// <summary>
        /// The guard, pointed at code written to defeat it.
        /// </summary>
        /// <remarks>
        /// Without this, the passing test above would mean either "the module is
        /// clean" or "the guard has stopped working", with no way to tell which.
        /// Each assertion names one route a float can take, so a detection path
        /// that regresses says which one.
        /// </remarks>
        [Test]
        public void TheGuardCatchesDeliberatelyPoisonedCode()
        {
            var violations = FloatFreeAssemblyGuard.FindViolations(
                typeof(DeliberatelyFloatingPoint).Assembly.Location,
                PoisonedNamespace);

            AssertCaught(violations, nameof(DeliberatelyFloatingPoint.DriftingScale), "the field is floating-point");
            AssertCaught(violations, nameof(DeliberatelyFloatingPoint.ReturnsAFloat), "the return type is floating-point");
            AssertCaught(violations, nameof(DeliberatelyFloatingPoint.TakesAFloat), "a parameter is floating-point");
            AssertCaught(violations, nameof(DeliberatelyFloatingPoint.AccumulatesInDouble), "a local variable is floating-point");

            // The one that no signature and no local declares.
            AssertCaught(violations, nameof(DeliberatelyFloatingPoint.SmuggledThroughACall), "conv.r8");
            AssertCaught(violations, nameof(DeliberatelyFloatingPoint.SmuggledThroughACall), "Sqrt");
        }

        /// <summary>
        /// A prefix that matches nothing must fail loudly rather than report a
        /// clean bill of health for an empty set.
        /// </summary>
        [Test]
        public void AGuardThatWouldInspectNothingRefusesToPass()
        {
            Assert.Throws<InvalidOperationException>(() => FloatFreeAssemblyGuard.FindViolations(
                typeof(Fix64).Assembly.Location,
                "Crossfire.Sim.ThisNamespaceDoesNotExist"));
        }

        private static void AssertCaught(
            System.Collections.Generic.IReadOnlyList<string> violations,
            string member,
            string expectedReason)
        {
            var forMember = violations.Where(entry => entry.Contains("." + member + ":", StringComparison.Ordinal)).ToList();

            Assert.That(
                forMember,
                Is.Not.Empty,
                member + " went unreported entirely. Reported:" + Environment.NewLine
                + string.Join(Environment.NewLine, violations));

            Assert.That(
                forMember.Any(entry => entry.Contains(expectedReason, StringComparison.Ordinal)),
                Is.True,
                member + " was reported, but not for '" + expectedReason + "'. Reported:"
                + Environment.NewLine + string.Join(Environment.NewLine, forMember));
        }
    }
}
