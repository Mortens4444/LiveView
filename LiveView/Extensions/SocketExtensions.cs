using System;
using System.Net;
using System.Net.Sockets;

namespace LiveView.Extensions
{
    public static class SocketExtensions
    {
        /// <summary>The remote end point; null when the connection is already closed (reading it from a disposed socket throws an exception).</summary>
        public static EndPoint GetRemoteEndPointOrNull(this Socket socket)
        {
            try
            {
                return socket?.RemoteEndPoint;
            }
            catch (Exception ex) when (ex is ObjectDisposedException || ex is SocketException)
            {
                return null;
            }
        }
    }
}
