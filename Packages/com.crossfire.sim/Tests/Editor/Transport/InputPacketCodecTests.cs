#nullable enable

using System;
using Crossfire.Sim.FixedPoint;
using Crossfire.Sim.Lockstep;
using Crossfire.Sim.Simulation;
using Crossfire.Sim.Tests.FixedPoint;
using Crossfire.Sim.Transport;
using NUnit.Framework;

namespace Crossfire.Sim.Tests.Transport
{
    [TestFixture]
    public sealed class InputPacketCodecTests
    {
        [Test]
        public void EveryFieldSurvivesTheRoundTrip()
        {
            var sampler = new DeterministicSampler(0x9E3779B97F4A7C15UL);
            var buffer = new byte[InputPacketCodec.PacketSize];

            for (var iteration = 0; iteration < 4096; iteration++)
            {
                var original = new InputPacket(
                    (iteration & 1) == 0 ? PlayerSlot.Bottom : PlayerSlot.Top,
                    Math.Abs(sampler.NextSigned(40)),
                    new PlayerInput(
                        Fix64.FromRaw(sampler.NextSigned(40)),
                        (sampler.NextUInt64() & 1UL) != 0UL,
                        (int)(sampler.NextUInt64() % 32UL),
                        (sampler.NextUInt64() & 1UL) != 0UL));

                InputPacketCodec.Write(original, buffer, 0);

                var restored = InputPacketCodec.Read(buffer, 0);

                Assert.That(restored.Slot, Is.EqualTo(original.Slot));
                Assert.That(restored.Tick, Is.EqualTo(original.Tick));
                Assert.That(restored.Input.AimRadians, Is.EqualTo(original.Input.AimRadians));
                Assert.That(restored.Input.Fire, Is.EqualTo(original.Input.Fire));
                Assert.That(restored.Input.ReloadYield, Is.EqualTo(original.Input.ReloadYield));
                Assert.That(restored.Input.Quit, Is.EqualTo(original.Input.Quit));
            }
        }

        /// <summary>
        /// The byte order is part of the protocol, so it is written down here
        /// rather than left to whatever the machine that ran the test happens to
        /// use. Two devices that disagreed about this would desync on tick zero.
        /// </summary>
        [Test]
        public void TheByteOrderIsLittleEndianAndFixed()
        {
            var buffer = new byte[InputPacketCodec.PacketSize];

            InputPacketCodec.Write(
                new InputPacket(
                    PlayerSlot.Top,
                    0x0102030405060708L,
                    new PlayerInput(Fix64.FromRaw(0x1112131415161718L), true, 0x21222324, true)),
                buffer,
                0);

            Assert.That(buffer[0], Is.EqualTo((byte)PlayerSlot.Top), "slot");

            Assert.That(buffer[1], Is.EqualTo(0x08), "tick, least significant byte first");
            Assert.That(buffer[8], Is.EqualTo(0x01), "tick, most significant byte last");

            Assert.That(buffer[9], Is.EqualTo(0x18), "aim, least significant byte first");
            Assert.That(buffer[16], Is.EqualTo(0x11), "aim, most significant byte last");

            Assert.That(buffer[17], Is.EqualTo(0x03), "fire and quit flags");

            Assert.That(buffer[18], Is.EqualTo(0x24), "reload, least significant byte first");
            Assert.That(buffer[21], Is.EqualTo(0x21), "reload, most significant byte last");
        }

        [Test]
        public void PacketsPackBackToBackWithoutFraming()
        {
            var buffer = new byte[InputPacketCodec.PacketSize * 3];

            for (var index = 0; index < 3; index++)
            {
                InputPacketCodec.Write(
                    new InputPacket(PlayerSlot.Bottom, index, PlayerInput.Idle.WithReload(index)),
                    buffer,
                    index * InputPacketCodec.PacketSize);
            }

            for (var index = 0; index < 3; index++)
            {
                var packet = InputPacketCodec.Read(buffer, index * InputPacketCodec.PacketSize);

                Assert.That(packet.Tick, Is.EqualTo((long)index));
                Assert.That(packet.Input.ReloadYield, Is.EqualTo(index));
            }
        }

        /// <summary>
        /// A stream that has lost alignment decodes into values that are
        /// structurally fine and semantically invented. Feeding one of those to
        /// a peer is a desync with no bug anywhere near it, so the only safe
        /// answer is to refuse.
        /// </summary>
        [Test]
        public void AMisalignedStreamIsRefusedRatherThanInvented()
        {
            var buffer = new byte[InputPacketCodec.PacketSize];

            InputPacketCodec.Write(
                new InputPacket(PlayerSlot.Bottom, 42L, PlayerInput.Idle),
                buffer,
                0);

            Assert.That(InputPacketCodec.Read(buffer, 0).Tick, Is.EqualTo(42L), "reads when aligned");

            // A slot that does not exist.
            buffer[0] = 7;
            Assert.Throws<FormatException>(() => InputPacketCodec.Read(buffer, 0));
            buffer[0] = (byte)PlayerSlot.Bottom;

            // A tick before the match began.
            buffer[8] = 0xFF;
            Assert.Throws<FormatException>(() => InputPacketCodec.Read(buffer, 0));
            buffer[8] = 0;

            // Flag bits this version does not define.
            buffer[17] = 0x40;
            Assert.Throws<FormatException>(() => InputPacketCodec.Read(buffer, 0));
            buffer[17] = 0;

            // A negative number of balls.
            buffer[21] = 0xFF;
            Assert.Throws<FormatException>(() => InputPacketCodec.Read(buffer, 0));
        }

        [Test]
        public void ReadingOrWritingPastTheEndIsRefused()
        {
            var buffer = new byte[InputPacketCodec.PacketSize];
            var packet = new InputPacket(PlayerSlot.Bottom, 0L, PlayerInput.Idle);

            Assert.Throws<ArgumentOutOfRangeException>(
                () => InputPacketCodec.Write(packet, buffer, 1));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => InputPacketCodec.Read(buffer, 1));
            Assert.Throws<ArgumentNullException>(
                () => InputPacketCodec.Write(packet, null!, 0));
        }
    }
}
