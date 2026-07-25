#nullable enable

using System;
using Crossfire.Sim.FixedPoint;
using Crossfire.Sim.Lockstep;
using Crossfire.Sim.Simulation;

namespace Crossfire.Sim.Transport
{
    /// <summary>
    /// Turns a player's intent into bytes on a wire, and back.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Twenty-two bytes per tick per player. That is the whole cost of lockstep
    /// networking: two aim angles, a couple of flags and a small count, twice a
    /// tick. Nothing about the board is ever sent, because both peers derive it.
    /// </para>
    /// <para>
    /// <b>Every field is written by explicit shifts, never
    /// <c>BitConverter</c>.</b> That type writes in whatever order the machine
    /// happens to use, and the whole point of this project is that two machines
    /// which might not agree about anything else still agree about the match. A
    /// byte order that depends on the host is the same class of mistake as a
    /// float in the simulation: invisible until the two ends differ, and then
    /// catastrophic.
    /// </para>
    /// <para>
    /// Records are fixed size, so a stream stays aligned without length
    /// prefixes and the relay can forward bytes without understanding them.
    /// </para>
    /// </remarks>
    public static class InputPacketCodec
    {
        /// <summary>Bytes per packet. Fixed, so framing is just counting.</summary>
        public const int PacketSize = 22;

        private const int FireBit = 1;
        private const int QuitBit = 2;

        /// <summary>Writes one packet at the given offset.</summary>
        public static void Write(InputPacket packet, byte[] destination, int offset)
        {
            if (destination == null)
            {
                throw new ArgumentNullException(nameof(destination));
            }

            if (offset < 0 || offset + PacketSize > destination.Length)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(offset), offset, "A whole packet must fit at that offset.");
            }

            destination[offset] = (byte)packet.Slot;

            WriteInt64(destination, offset + 1, packet.Tick);
            WriteInt64(destination, offset + 9, packet.Input.AimRadians.RawValue);

            var flags = 0;

            if (packet.Input.Fire)
            {
                flags |= FireBit;
            }

            if (packet.Input.Quit)
            {
                flags |= QuitBit;
            }

            destination[offset + 17] = (byte)flags;

            WriteInt32(destination, offset + 18, packet.Input.ReloadYield);
        }

        /// <summary>
        /// Reads one packet, refusing anything that cannot have been written by
        /// <see cref="Write"/>.
        /// </summary>
        /// <remarks>
        /// The validation matters more than it looks. A stream that has lost
        /// alignment decodes into values that are structurally fine and
        /// semantically nonsense — a plausible tick, a plausible aim — and
        /// feeding those to a peer is a desync with no bug anywhere near it.
        /// Refusing loudly is the only safe answer, because there is no way to
        /// tell a corrupted packet from a real one once it parses.
        /// </remarks>
        public static InputPacket Read(byte[] source, int offset)
        {
            if (source == null)
            {
                throw new ArgumentNullException(nameof(source));
            }

            if (offset < 0 || offset + PacketSize > source.Length)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(offset), offset, "A whole packet must be available at that offset.");
            }

            var slot = source[offset];

            if (slot > (byte)PlayerSlot.Top)
            {
                throw new FormatException(
                    "Packet names player slot " + slot + ", which does not exist. The stream "
                    + "has lost alignment; anything read after this point is invented.");
            }

            var tick = ReadInt64(source, offset + 1);

            if (tick < 0L)
            {
                throw new FormatException(
                    "Packet is stamped for tick " + tick + ". Ticks are not negative, so the "
                    + "stream has lost alignment.");
            }

            var flags = source[offset + 17];

            if ((flags & ~(FireBit | QuitBit)) != 0)
            {
                throw new FormatException(
                    "Packet carries unknown flag bits (0x" + flags.ToString("X2")
                    + "). Either the stream has lost alignment or the two ends are "
                    + "running different versions of this codec.");
            }

            var reloadYield = ReadInt32(source, offset + 18);

            if (reloadYield < 0)
            {
                throw new FormatException(
                    "Packet asks to reload " + reloadYield + " balls. The stream has lost "
                    + "alignment.");
            }

            var input = new PlayerInput(
                Fix64.FromRaw(ReadInt64(source, offset + 9)),
                (flags & FireBit) != 0,
                reloadYield,
                (flags & QuitBit) != 0);

            return new InputPacket((PlayerSlot)slot, tick, input);
        }

        private static void WriteInt64(byte[] destination, int offset, long value)
        {
            var bits = unchecked((ulong)value);

            for (var index = 0; index < 8; index++)
            {
                destination[offset + index] = (byte)((bits >> (index * 8)) & 0xFFUL);
            }
        }

        private static long ReadInt64(byte[] source, int offset)
        {
            var bits = 0UL;

            for (var index = 0; index < 8; index++)
            {
                bits |= (ulong)source[offset + index] << (index * 8);
            }

            return unchecked((long)bits);
        }

        private static void WriteInt32(byte[] destination, int offset, int value)
        {
            var bits = unchecked((uint)value);

            for (var index = 0; index < 4; index++)
            {
                destination[offset + index] = (byte)((bits >> (index * 8)) & 0xFFU);
            }
        }

        private static int ReadInt32(byte[] source, int offset)
        {
            var bits = 0U;

            for (var index = 0; index < 4; index++)
            {
                bits |= (uint)source[offset + index] << (index * 8);
            }

            return unchecked((int)bits);
        }
    }
}
