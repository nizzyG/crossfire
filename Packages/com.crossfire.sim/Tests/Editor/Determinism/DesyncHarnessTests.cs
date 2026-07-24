#nullable enable

using System.Globalization;
using Crossfire.Sim.Determinism;
using Crossfire.Sim.Tests.Simulation;
using NUnit.Framework;

namespace Crossfire.Sim.Tests.Determinism
{
    /// <summary>
    /// The keystone. If anything in this fixture goes red, it is the most
    /// important signal in the project — see
    /// <see cref="DeterminismHarness"/> for what to do about it.
    /// </summary>
    [TestFixture]
    public sealed class DesyncHarnessTests
    {
        /// <summary>
        /// Spec story 16, asserted rather than assumed. Two runs, no shared
        /// state, one recorded input stream: byte-identical at every tick.
        /// </summary>
        [Test]
        public void TwoRunsOfTheRecordingAgreeAtEveryTick()
        {
            var tape = ScriptedMatch.Tape();

            var comparison = TraceComparison.Compare(
                DeterminismHarness.Replay(tape),
                DeterminismHarness.Replay(tape));

            Assert.That(comparison.Agree, Is.True, comparison.Summary);
            Assert.That(comparison.FirstDivergentTick, Is.EqualTo(-1));
        }

        /// <summary>
        /// The cross-architecture assertion. Both continuous-integration legs
        /// run this and compare against the same committed number, so agreeing
        /// with each other is not enough — they have to agree with what was
        /// true when the physics was last deliberately changed.
        /// </summary>
        [Test]
        public void TheRecordingFoldsToTheCommittedDigest()
        {
            var trace = DeterminismHarness.Replay(ScriptedMatch.Tape());

            Assert.That(
                trace.Digest,
                Is.EqualTo(ScriptedMatch.ExpectedDigest),
                "The recording folded to 0x"
                + trace.Digest.ToString("X16", CultureInfo.InvariantCulture)
                + " rather than the committed 0x"
                + ScriptedMatch.ExpectedDigest.ToString("X16", CultureInfo.InvariantCulture)
                + "."
                + " If this differs between the x86 and arm64 legs, the two "
                + "architectures no longer simulate the same match and lockstep "
                + "is unsound — find the divergence, do not re-record this number. "
                + "If it differs on both legs identically, the physics changed; "
                + "re-derive it deliberately and say so in the commit.");
        }

        [Test]
        public void TheTraceCoversTheWholeRecording()
        {
            var trace = DeterminismHarness.Replay(ScriptedMatch.Tape());

            Assert.That(trace.TickCount, Is.EqualTo(ScriptedMatch.Ticks));
            Assert.That(trace.Digest, Is.Not.EqualTo(0UL));
        }

        /// <summary>
        /// A recording that made nothing happen would satisfy every assertion
        /// above it while proving nothing at all.
        /// </summary>
        [Test]
        public void TheRecordingActuallyExercisesTheSimulation()
        {
            var trace = DeterminismHarness.Replay(ScriptedMatch.Tape());

            Assert.That(
                trace.HashAt(0),
                Is.Not.EqualTo(trace.HashAt(trace.TickCount - 1)),
                "the state moved");

            // Count how many ticks changed anything. A recording where the board
            // settles early would be technically deterministic and useless.
            var changes = 0;

            for (var tick = 1; tick < trace.TickCount; tick++)
            {
                if (trace.HashAt(tick) != trace.HashAt(tick - 1))
                {
                    changes++;
                }
            }

            Assert.That(
                changes,
                Is.GreaterThan(trace.TickCount / 2),
                "the board is busy for most of the recording, not settled");
        }

        [Test]
        public void AnEmptyRecordingIsRefusedRatherThanPassed()
        {
            // Replaying nothing would agree with replaying nothing, which is the
            // most comfortable way for a harness to be useless.
            Assert.Throws<System.ArgumentException>(
                () => DeterminismHarness.Replay(new Crossfire.Sim.Simulation.TickInput[0]));
        }

        [Test]
        public void ATraceSurvivesBeingWrittenDownAndReadBack()
        {
            var original = DeterminismHarness.Replay(ScriptedMatch.Tape());
            var restored = DeterminismTrace.Parse(original.ToText());

            var comparison = TraceComparison.Compare(original, restored);

            Assert.That(comparison.Agree, Is.True, comparison.Summary);
            Assert.That(restored.Digest, Is.EqualTo(original.Digest));
            Assert.That(restored.TickCount, Is.EqualTo(original.TickCount));
        }

        /// <summary>
        /// Writes this run's trace where the build asked for it, so the two
        /// architectures' traces can be compared against each other rather than
        /// only against a committed number.
        /// </summary>
        /// <remarks>
        /// The committed digest catches either leg drifting from known-good;
        /// comparing the legs to each other catches them disagreeing, and says
        /// on which tick. Neither subsumes the other: two legs that drifted
        /// together would agree with each other and fail the digest, and two
        /// legs that disagree would each need the other's trace to say where.
        /// </remarks>
        [Test]
        public void TheTraceIsEmittedWhenTheBuildAsksForIt()
        {
            var path = System.Environment.GetEnvironmentVariable("CROSSFIRE_TRACE_PATH");

            if (string.IsNullOrEmpty(path))
            {
                Assert.Pass(
                    "No trace requested. Continuous integration sets CROSSFIRE_TRACE_PATH "
                    + "so both architectures' traces can be compared.");
                return;
            }

            var trace = DeterminismHarness.Replay(ScriptedMatch.Tape());
            var directory = System.IO.Path.GetDirectoryName(path);

            if (!string.IsNullOrEmpty(directory))
            {
                System.IO.Directory.CreateDirectory(directory);
            }

            System.IO.File.WriteAllText(path, trace.ToText());

            // Read back what was written. A truncated or unwritable artifact
            // should fail here, where the cause is obvious, rather than in the
            // comparison job where it would look like a desync.
            var restored = DeterminismTrace.Parse(System.IO.File.ReadAllText(path));
            var comparison = TraceComparison.Compare(trace, restored);

            Assert.That(comparison.Agree, Is.True, comparison.Summary);
        }

        [Test]
        public void SomethingThatIsNotATraceIsRejected()
        {
            Assert.Throws<System.FormatException>(() => DeterminismTrace.Parse("hello"));
            Assert.Throws<System.FormatException>(
                () => DeterminismTrace.Parse("crossfire-determinism-trace/1\nticks 2\ndigest 0\n"));
        }
    }
}
