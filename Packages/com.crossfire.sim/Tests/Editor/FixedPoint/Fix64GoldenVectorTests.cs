#nullable enable

using System.Globalization;
using NUnit.Framework;

namespace Crossfire.Sim.Tests.FixedPoint
{
    /// <summary>
    /// The cross-platform assertion: an x86 host and an ARM one must fold the
    /// whole fixed-point surface down to the same number.
    /// </summary>
    [TestFixture]
    public sealed class Fix64GoldenVectorTests
    {
        [Test]
        public void EveryOperationFoldsToTheCommittedHash()
        {
            var actual = Fix64GoldenVectors.Compute();

            Assert.That(
                actual,
                Is.EqualTo(Fix64GoldenVectors.ExpectedHash),
                "The fixed-point sweep produced 0x"
                + actual.ToString("X16", CultureInfo.InvariantCulture)
                + " rather than the committed 0x"
                + Fix64GoldenVectors.ExpectedHash.ToString("X16", CultureInfo.InvariantCulture)
                + ". If this differs between the x86 and ARM legs, the two "
                + "architectures disagree and lockstep cannot hold. If it differs "
                + "on both, an operation's numeric behaviour has changed.");
        }

        /// <summary>
        /// A sweep that silently stopped running would leave the starting value
        /// untouched, and comparing that against itself would pass forever.
        /// </summary>
        [Test]
        public void TheSweepActuallyRuns()
        {
            Assert.That(
                Fix64GoldenVectors.ExpectedHash,
                Is.Not.EqualTo(Fix64GoldenVectors.FnvOffsetBasis));
        }

        [Test]
        public void TheSweepIsReproducibleWithinAProcess()
        {
            Assert.That(Fix64GoldenVectors.Compute(), Is.EqualTo(Fix64GoldenVectors.Compute()));
        }
    }
}
