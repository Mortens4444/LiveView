using System;
using System.Net.Sockets;
using System.Threading;

namespace LiveView.Services.Network
{
    public static class ServerStarter
    {
        /// <summary>
        /// Starts a server on a port that may be in use for a while (e.g. by the previous LiveView, which is still stopping).
        /// </summary>
        /// <returns>Null when the server has been started, otherwise the error of the last attempt.</returns>
        public static SocketException TryStart(Action start, int attempts, TimeSpan delay)
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    start();
                    return null;
                }
                catch (SocketException ex)
                {
                    if (attempt >= attempts)
                    {
                        return ex;
                    }

                    Thread.Sleep(delay);
                }
            }
        }
    }
}
