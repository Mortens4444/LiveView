using Database.Enums;
using System;

namespace LiveView.Core.Services
{
    /// <summary>
    /// Lets only the PTZ messages through that the user may send (see <see cref="PtzPermission"/>), for the senders that have no buttons to disable: the joystick.
    /// The stop of a move that was let through always goes through: a camera must not go on turning because the user has logged out meanwhile.
    /// </summary>
    public sealed class PtzMessageFilter
    {
        private readonly Func<CameraFunctionType, bool> mayUse;
        private readonly object sync = new object();
        private bool moving;

        public PtzMessageFilter(Func<CameraFunctionType, bool> mayUse)
        {
            this.mayUse = mayUse ?? throw new ArgumentNullException(nameof(mayUse));
        }

        /// <param name="message">A <see cref="Enums.Network.NetworkCommand"/>; one that is not a PTZ command needs no permission here.</param>
        public bool MaySend(string message)
        {
            if (!PtzPermission.TryGetFunction(message, out var function))
            {
                return true;
            }

            lock (sync)
            {
                if (function == CameraFunctionType.PTZ_Stop)
                {
                    var wasMoving = moving;
                    moving = false;
                    return wasMoving || mayUse(function);
                }

                var allowed = mayUse(function);
                moving |= allowed && function != CameraFunctionType.PTZ_Load_Preset_0;
                return allowed;
            }
        }
    }
}
