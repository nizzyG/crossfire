#nullable enable

using System;
using System.Net.Sockets;
using Crossfire.Sim.Lockstep;
using Crossfire.Sim.Simulation;

namespace Crossfire.Sim.Transport
{
    /// <summary>
    /// The link to the other player, over a real socket.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The same <see cref="IInputChannel"/> that <c>SimulatedLink</c> implements
    /// for tests, so nothing above it changes: the peer, the simulation, the
    /// lifecycle and the keystone were all written against this seam and cannot
    /// tell which side of it they are on. That is the claim Ticket 6 exists to
    /// cash — and it is checked by playing the recorded match through a real
    /// socket and requiring the same digest a single simulation produces with no
    /// network at all.
    /// </para>
    /// <para>
    /// Reads are polled rather than threaded. A background reader would need a
    /// queue, and a queue between threads is a place where arrival order becomes
    /// a function of scheduling — which is exactly the class of thing the desync
    /// guide warns about. Polling a socket once per frame is ample at sixty
    /// ticks a second and has no such surface. It also means everything here
    /// happens on the caller's thread, so a failure is reported where it can be
    /// understood.
    /// </para>
    /// </remarks>
    public sealed class NetworkInputChannel : IInputChannel, IDisposable
    {
        private readonly TcpClient _client;
        private readonly NetworkStream _stream;
        private readonly byte[] _outgoing = new byte[InputPacketCodec.PacketSize];
        private readonly byte[] _incoming = new byte[InputPacketCodec.PacketSize * 64];

        private int _buffered;
        private int _consumed;

        private NetworkInputChannel(TcpClient client, PlayerSlot slot)
        {
            _client = client;
            _stream = client.GetStream();
            Slot = slot;
        }

        /// <summary>
        /// Which end of the board the relay assigned this player.
        /// </summary>
        /// <remarks>
        /// Told, not chosen. Two devices each configured to believe they are the
        /// bottom player would produce a match where both sides simulate the
        /// same inputs into different slots — a desync from the first tick, with
        /// nothing wrong in any code.
        /// </remarks>
        public PlayerSlot Slot { get; }

        /// <summary>False once the socket has gone.</summary>
        /// <remarks>
        /// A clean close is a definite answer and worth distinguishing from
        /// silence. A phone that drops off wifi gives neither — it simply stops
        /// sending, which is what the peer's silence detection is for.
        /// </remarks>
        public bool IsConnected { get; private set; } = true;

        /// <summary>
        /// Connects to the relay and waits to be told which player this is.
        /// </summary>
        public static NetworkInputChannel Connect(string host, int port, TimeSpan greetingTimeout)
        {
            var client = new TcpClient
            {
                NoDelay = true,
            };

            client.Connect(host, port);

            var stream = client.GetStream();
            var deadline = DateTime.UtcNow + greetingTimeout;

            while (!stream.DataAvailable)
            {
                if (DateTime.UtcNow > deadline)
                {
                    client.Close();

                    throw new TimeoutException(
                        "The relay accepted the connection but never said which player this is. "
                        + "Either it already has two players, or it is not a Crossfire relay.");
                }

                System.Threading.Thread.Sleep(1);
            }

            var greeting = stream.ReadByte();

            if (greeting != (int)PlayerSlot.Bottom && greeting != (int)PlayerSlot.Top)
            {
                client.Close();

                throw new FormatException(
                    "The relay's greeting was " + greeting + ", which is not a player slot.");
            }

            return new NetworkInputChannel(client, (PlayerSlot)greeting);
        }

        public void Send(InputPacket packet)
        {
            if (!IsConnected)
            {
                return;
            }

            InputPacketCodec.Write(packet, _outgoing, 0);

            try
            {
                _stream.Write(_outgoing, 0, _outgoing.Length);
            }
            catch (Exception exception) when (SocketFailure.IsDisconnect(exception))
            {
                IsConnected = false;
            }
        }

        public bool TryReceive(out InputPacket packet)
        {
            if (TryTakeBuffered(out packet))
            {
                return true;
            }

            FillFromSocket();

            return TryTakeBuffered(out packet);
        }

        public void Dispose()
        {
            IsConnected = false;

            try
            {
                _client.Close();
            }
            catch (Exception exception) when (SocketFailure.IsDisconnect(exception))
            {
                // Already gone.
            }
        }

        private bool TryTakeBuffered(out InputPacket packet)
        {
            if (_buffered - _consumed < InputPacketCodec.PacketSize)
            {
                packet = default;
                return false;
            }

            packet = InputPacketCodec.Read(_incoming, _consumed);
            _consumed += InputPacketCodec.PacketSize;

            return true;
        }

        /// <summary>
        /// Takes whatever has arrived, keeping any part-packet for next time.
        /// </summary>
        /// <remarks>
        /// TCP is a stream, not a sequence of messages: a read can return half a
        /// packet, or three and a bit. Carrying the remainder forward is what
        /// keeps the stream aligned — and misalignment is not a garbled message
        /// but a plausible-looking one, which the codec refuses precisely
        /// because it could not otherwise be spotted.
        /// </remarks>
        private void FillFromSocket()
        {
            if (_consumed > 0)
            {
                var remaining = _buffered - _consumed;

                if (remaining > 0)
                {
                    Array.Copy(_incoming, _consumed, _incoming, 0, remaining);
                }

                _buffered = remaining;
                _consumed = 0;
            }

            if (!IsConnected)
            {
                return;
            }

            try
            {
                while (_stream.DataAvailable && _buffered < _incoming.Length)
                {
                    var read = _stream.Read(_incoming, _buffered, _incoming.Length - _buffered);

                    if (read <= 0)
                    {
                        IsConnected = false;
                        return;
                    }

                    _buffered += read;
                }
            }
            catch (Exception exception) when (SocketFailure.IsDisconnect(exception))
            {
                IsConnected = false;
            }
        }

    }
}
