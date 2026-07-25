#nullable enable

using System;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;
using Crossfire.Sim.Transport;

namespace Crossfire.Tools.Relay
{
    /// <summary>
    /// Runs the development relay so two phones on the same wifi can play each
    /// other.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Start this on the machine the phones can see, point both devices at the
    /// address it prints, and that is the whole of the networking setup. No
    /// account, no cost, no vendor, nothing to keep running afterwards.
    /// </para>
    /// <para>
    /// It prints the machine's own addresses because the single most common way
    /// to lose an afternoon here is typing <c>127.0.0.1</c> into a phone, where
    /// it means the phone.
    /// </para>
    /// </remarks>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            var port = RelayServer.DefaultPort;

            if (args.Length > 0 && !int.TryParse(
                    args[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out port))
            {
                Console.Error.WriteLine("usage: Crossfire.Tools.Relay [port]");
                return 1;
            }

            using (var relay = RelayServer.Listen(port))
            {
                Console.WriteLine("Crossfire development relay, listening on port "
                    + relay.Port.ToString(CultureInfo.InvariantCulture) + ".");
                Console.WriteLine();

                PrintReachableAddresses(relay.Port);

                Console.WriteLine();
                Console.WriteLine("Waiting for two players. Press Ctrl+C to stop.");

                var connected = -1;

                while (true)
                {
                    var now = relay.ConnectedCount;

                    if (now != connected)
                    {
                        connected = now;
                        Console.WriteLine("Players connected: "
                            + connected.ToString(CultureInfo.InvariantCulture) + " of 2.");
                    }

                    Thread.Sleep(200);
                }
            }
        }

        /// <summary>
        /// Prints the addresses a phone on the same network can actually reach.
        /// </summary>
        private static void PrintReachableAddresses(int port)
        {
            Console.WriteLine("Point both devices at one of these — not at 127.0.0.1,");
            Console.WriteLine("which on a phone means the phone:");
            Console.WriteLine();

            var found = false;

            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (adapter.OperationalStatus != OperationalStatus.Up
                    || adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                {
                    continue;
                }

                foreach (var address in adapter.GetIPProperties().UnicastAddresses)
                {
                    if (address.Address.AddressFamily != AddressFamily.InterNetwork
                        || IPAddress.IsLoopback(address.Address))
                    {
                        continue;
                    }

                    Console.WriteLine("    " + address.Address + ":"
                        + port.ToString(CultureInfo.InvariantCulture)
                        + "    (" + adapter.Name + ")");

                    found = true;
                }
            }

            if (!found)
            {
                Console.WriteLine("    (no network adapter is up — is wifi connected?)");
            }

            Console.WriteLine();
            Console.WriteLine("Several will usually be listed, because virtual adapters");
            Console.WriteLine("(Hyper-V, WSL, a VPN) look the same from here. The one you want");
            Console.WriteLine("shares its first three numbers with the phone's own wifi address —");
            Console.WriteLine("check that under the network's details in the phone's settings.");
            Console.WriteLine("If the devices cannot reach it, the firewall is the usual reason:");
            Console.WriteLine("    New-NetFirewallRule -DisplayName 'Crossfire relay' "
                + "-Direction Inbound -Action Allow -Protocol TCP -LocalPort "
                + port.ToString(CultureInfo.InvariantCulture) + " -Profile Private");
        }
    }
}
