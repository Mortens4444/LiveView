using System;

namespace LiveView.Services
{
    /// <summary>
    /// Tells when it is worth looking for a device: only after the list of the connected devices has changed. Looking for a joystick takes DirectInput
    /// about 0.4 seconds of processor time, which must not be spent again and again on a computer without one.
    /// </summary>
    public sealed class DeviceSearch
    {
        /// <summary>A device that has just been plugged in cannot be opened at once.</summary>
        public const int AttemptsAfterAChange = 4;

        private readonly Func<string> getDevices;
        private string devices;
        private int attemptsLeft;

        /// <param name="getDevices">The identifiers of the connected devices; it has to be cheap.</param>
        public DeviceSearch(Func<string> getDevices)
        {
            this.getDevices = getDevices ?? throw new ArgumentNullException(nameof(getDevices));
            devices = getDevices();
        }

        /// <summary>The device was lost: it is looked for even if the list does not change.</summary>
        public void Restart()
        {
            attemptsLeft = AttemptsAfterAChange;
        }

        public bool IsDue()
        {
            var current = getDevices();
            if (current != devices)
            {
                devices = current;
                Restart();
            }

            if (attemptsLeft == 0)
            {
                return false;
            }

            attemptsLeft--;
            return true;
        }
    }
}
