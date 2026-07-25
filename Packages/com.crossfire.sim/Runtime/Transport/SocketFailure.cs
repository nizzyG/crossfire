#nullable enable

using System;
using System.IO;
using System.Net.Sockets;

namespace Crossfire.Sim.Transport
{
    /// <summary>
    /// Tells a connection ending from a genuine fault.
    /// </summary>
    /// <remarks>
    /// Shared by both ends of the transport rather than written out twice. If
    /// the two lists drifted apart, one side would treat a dropped connection as
    /// an ordinary disconnection and the other would throw — and the difference
    /// would only show up when a phone actually left the wifi, which is the
    /// least convenient moment to discover it.
    /// </remarks>
    internal static class SocketFailure
    {
        /// <summary>
        /// Whether this exception means the other end has gone, rather than
        /// something being wrong here.
        /// </summary>
        internal static bool IsDisconnect(Exception exception)
        {
            return exception is IOException
                || exception is SocketException
                || exception is ObjectDisposedException
                || exception is InvalidOperationException;
        }
    }
}
