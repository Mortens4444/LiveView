using System;

namespace LiveView.Core.Services
{
    /// <summary>
    /// Tells when a joystick that has just been connected stands still, so that its position can become its middle: it may be in a hand while it is plugged in,
    /// and some steering wheels turn by themselves then. A middle taken during that would keep the camera moving.
    /// </summary>
    public sealed class JoystickRest
    {
        /// <summary>The joystick is read ten times a second.</summary>
        public const int NeededReadings = 10;

        /// <summary>Of the 65536 positions of an axis.</summary>
        public const int Tolerance = 500;

        private int firstX;
        private int firstY;
        private int readings;

        public bool IsReached => readings >= NeededReadings;

        /// <summary>Returns true when the joystick has not moved for <see cref="NeededReadings"/> readings. Once reached, it stays so.</summary>
        public bool Add(int x, int y)
        {
            if (IsReached)
            {
                return true;
            }

            if (readings == 0 || Math.Abs(x - firstX) > Tolerance || Math.Abs(y - firstY) > Tolerance)
            {
                firstX = x;
                firstY = y;
                readings = 0;
            }

            readings++;
            return IsReached;
        }
    }
}
