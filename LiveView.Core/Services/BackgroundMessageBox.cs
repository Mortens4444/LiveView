using System;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Core.Services
{
    /// <summary>
    /// Shows a message box without blocking the caller. While one is shown, the next ones are dropped: a keyboard with a wrong setting could open hundreds of them.
    /// It is for threads that receive the commands of a camera: while such a thread waits for the user, the stop of a moving camera would be lost.
    /// </summary>
    public sealed class BackgroundMessageBox
    {
        private int shown;

        /// <param name="show">Shows the message box, and returns when it is closed.</param>
        public void Show(Action show)
        {
            if (show == null)
            {
                throw new ArgumentNullException(nameof(show));
            }

            if (Interlocked.CompareExchange(ref shown, 1, 0) != 0)
            {
                return;
            }

            _ = Task.Run(() =>
            {
                try
                {
                    show();
                }
                finally
                {
                    Volatile.Write(ref shown, 0);
                }
            });
        }
    }
}
