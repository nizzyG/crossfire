#nullable enable

using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using Crossfire.Sim.Simulation;

namespace Crossfire.Sim.Transport
{
    /// <summary>
    /// A two-slot forwarder: whatever one player sends, the other receives.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Interim architecture, and deliberately so.</b> This runs on the
    /// development machine and the two phones reach it over the home wifi. It
    /// has no matchmaking, no rooms, no accounts, no persistence and exactly two
    /// slots, because Ticket 6's job is to answer "can two devices exchange
    /// lockstep inputs over a real socket" and nothing more. When real mobile
    /// conditions matter — carrier NAT, cellular jitter — this gets replaced
    /// wholesale by a hosted relay or a TURN stack. It is not a foundation; it
    /// is a plank.
    /// </para>
    /// <para>
    /// It does not understand what it forwards. Packets are a fixed size, so the
    /// stream stays aligned on its own and the relay can move bytes without
    /// parsing them. That is worth having even in a throwaway: a forwarder that
    /// understood the protocol would be a second place for the protocol to be
    /// wrong.
    /// </para>
    /// <para>
    /// When one side drops, the survivor is left connected and simply stops
    /// receiving. That is deliberate — it is what a real network drop looks
    /// like, and it is the case the peer's silence detection exists to handle.
    /// Closing the survivor's socket would be tidier and would exercise nothing.
    /// </para>
    /// </remarks>
    public sealed class RelayServer : IDisposable
    {
        /// <summary>The port the development relay listens on by default.</summary>
        public const int DefaultPort = 7777;

        private readonly TcpListener _listener;
        private readonly Thread _acceptThread;
        private readonly TcpClient?[] _slots = new TcpClient?[2];

        private volatile bool _running = true;

        public RelayServer(IPAddress address, int port)
        {
            _listener = new TcpListener(address, port);
            _listener.Start();

            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;

            _acceptThread = new Thread(AcceptLoop)
            {
                IsBackground = true,
                Name = "crossfire-relay-accept",
            };

            _acceptThread.Start();
        }

        /// <summary>Listens on every interface, so devices on the wifi can reach it.</summary>
        public static RelayServer Listen(int port = DefaultPort)
        {
            return new RelayServer(IPAddress.Any, port);
        }

        /// <summary>Listens on loopback only — for tests, where no device is involved.</summary>
        public static RelayServer ListenOnLoopback()
        {
            return new RelayServer(IPAddress.Loopback, 0);
        }

        /// <summary>The port actually bound, which matters when the port was chosen for us.</summary>
        public int Port { get; }

        /// <summary>How many players are currently attached.</summary>
        public int ConnectedCount
        {
            get
            {
                var count = 0;

                for (var slot = 0; slot < _slots.Length; slot++)
                {
                    if (_slots[slot] != null)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        public void Dispose()
        {
            _running = false;

            try
            {
                _listener.Stop();
            }
            catch (SocketException)
            {
                // Already torn down; nothing to salvage.
            }

            for (var slot = 0; slot < _slots.Length; slot++)
            {
                CloseSlot(slot);
            }

            // Milliseconds as an integer, not TimeSpan.FromSeconds: that takes a
            // double, and the float guard covers this whole assembly. Keeping
            // the boundary at "no floating point anywhere in Crossfire.Sim"
            // rather than carving out transport is worth a word change here —
            // the wire codec is somewhere a float would be a genuine disaster,
            // and a simple rule needs nobody to remember where it applies.
            _acceptThread.Join(2000);
        }

        private void AcceptLoop()
        {
            while (_running)
            {
                TcpClient client;

                try
                {
                    client = _listener.AcceptTcpClient();
                }
                catch (SocketException)
                {
                    return;
                }
                catch (InvalidOperationException)
                {
                    return;
                }

                var slot = ClaimFreeSlot(client);

                if (slot < 0)
                {
                    // Both seats taken. Refusing beats silently becoming a
                    // three-player game nobody designed.
                    client.Close();
                    continue;
                }

                StartPump(slot);
            }
        }

        private int ClaimFreeSlot(TcpClient client)
        {
            for (var slot = 0; slot < _slots.Length; slot++)
            {
                if (_slots[slot] != null)
                {
                    continue;
                }

                client.NoDelay = true;
                _slots[slot] = client;

                try
                {
                    // The greeting: one byte telling this player which end of
                    // the board they are. Assigned here rather than configured
                    // on each device, because two phones both believing they are
                    // the bottom player is a failure mode worth designing out.
                    client.GetStream().WriteByte((byte)(PlayerSlot)slot);
                }
                catch (Exception exception) when (SocketFailure.IsDisconnect(exception))
                {
                    _slots[slot] = null;
                    client.Close();
                    return -1;
                }

                return slot;
            }

            return -1;
        }

        private void StartPump(int fromSlot)
        {
            var pump = new Thread(() => Pump(fromSlot))
            {
                IsBackground = true,
                Name = "crossfire-relay-pump-" + fromSlot,
            };

            pump.Start();
        }

        /// <summary>Moves everything one player sends to the other.</summary>
        private void Pump(int fromSlot)
        {
            var toSlot = 1 - fromSlot;
            var buffer = new byte[InputPacketCodec.PacketSize * 32];

            while (_running)
            {
                var source = _slots[fromSlot];

                if (source == null)
                {
                    return;
                }

                int read;

                try
                {
                    read = source.GetStream().Read(buffer, 0, buffer.Length);
                }
                catch (Exception exception) when (SocketFailure.IsDisconnect(exception))
                {
                    break;
                }

                if (read <= 0)
                {
                    break;
                }

                var destination = _slots[toSlot];

                if (destination == null)
                {
                    // Nobody to forward to yet. Dropping is correct: the packet
                    // is stamped for a tick the absent peer has not reached, and
                    // it will be resent by the sender's scheduling horizon.
                    continue;
                }

                try
                {
                    destination.GetStream().Write(buffer, 0, read);
                }
                catch (Exception exception) when (SocketFailure.IsDisconnect(exception))
                {
                    break;
                }
            }

            CloseSlot(fromSlot);
        }

        private void CloseSlot(int slot)
        {
            var client = _slots[slot];

            if (client == null)
            {
                return;
            }

            _slots[slot] = null;

            try
            {
                client.Close();
            }
            catch (Exception exception) when (SocketFailure.IsDisconnect(exception))
            {
                // Closing a socket that is already gone is not a problem.
            }
        }

    }
}
