using System;
using Crossfire.Sim;
using NUnit.Framework;

namespace Crossfire.Sim.Tests
{
    [TestFixture]
    public sealed class FixedStepSimulationLoopTests
    {
        [Test]
        public void EqualElapsedTimeProducesSameTicksAcrossRenderFramePartitions()
        {
            var smoothFrames = new FixedStepSimulationLoop(ticksPerSecond: 60);
            var burstyFrames = new FixedStepSimulationLoop(ticksPerSecond: 60);

            for (var frame = 0; frame < 100; frame++)
            {
                smoothFrames.Advance(TimeSpan.FromMilliseconds(10));
            }

            for (var frame = 0; frame < 4; frame++)
            {
                burstyFrames.Advance(TimeSpan.FromMilliseconds(250));
            }

            Assert.That(smoothFrames.TickCount, Is.EqualTo(60));
            Assert.That(burstyFrames.TickCount, Is.EqualTo(60));
        }
    }
}
