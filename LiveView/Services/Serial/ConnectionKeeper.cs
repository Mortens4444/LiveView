using System;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Services.Serial
{
    /// <summary>
    /// Watches a connection in the background and opens it again after it was lost (the USB adapter of a keyboard was unplugged).
    /// It opens the connection the first time too, when the device was not there at the start.
    /// </summary>
    public sealed class ConnectionKeeper : IDisposable
    {
        private readonly Func<bool> isConnected;
        private readonly Action connect;
        private readonly Action onLost;
        private readonly Action onConnectedAgain;
        private readonly TimeSpan checkInterval;
        private readonly CancellationTokenSource cts = new CancellationTokenSource();

        /// <param name="connect">Opens the connection; it throws while the device is not there.</param>
        /// <param name="onLost">Called once for every lost connection.</param>
        public ConnectionKeeper(Func<bool> isConnected, Action connect, Action onLost, Action onConnectedAgain, TimeSpan checkInterval)
        {
            this.isConnected = isConnected ?? throw new ArgumentNullException(nameof(isConnected));
            this.connect = connect ?? throw new ArgumentNullException(nameof(connect));
            this.onLost = onLost ?? throw new ArgumentNullException(nameof(onLost));
            this.onConnectedAgain = onConnectedAgain ?? throw new ArgumentNullException(nameof(onConnectedAgain));
            this.checkInterval = checkInterval;
        }

        public void Start()
        {
            var connected = isConnected();
            var token = cts.Token;
            _ = Task.Run(() => KeepAsync(connected, token));
        }

        /// <summary>It does not wait for a connection that is being opened: that may take long.</summary>
        public void Dispose()
        {
            cts.Cancel();
        }

        private async Task KeepAsync(bool connected, CancellationToken token)
        {
            try
            {
                while (true)
                {
                    await Task.Delay(checkInterval, token).ConfigureAwait(false);
                    var isConnectedNow = TryTo(isConnected);
                    token.ThrowIfCancellationRequested();

                    if (connected && !isConnectedNow)
                    {
                        _ = TryTo(() => { onLost(); return true; });
                    }

                    if (!isConnectedNow)
                    {
                        isConnectedNow = TryTo(() => { connect(); return isConnected(); });
                        token.ThrowIfCancellationRequested();
                        if (isConnectedNow)
                        {
                            _ = TryTo(() => { onConnectedAgain(); return true; });
                        }
                    }

                    connected = isConnectedNow;
                }
            }
            catch (OperationCanceledException)
            {
                // Disposed
            }
        }

        /// <summary>Returns false after an exception: the device is still not there. The watching has to go on.</summary>
        private static bool TryTo(Func<bool> action)
        {
            try
            {
                return action();
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
