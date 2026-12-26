using LiveView.Core.Enums.Network;
using System;

namespace LiveView.Core.Services
{
    /// <summary>
    /// Turns the position of a joystick, read again and again, into PTZ commands: a command is sent only when the direction changes, and the stop only once after a move.
    /// A joystick at rest must send nothing: a stop also stops a camera that is on its way to a preset.
    /// Not thread safe: the polling thread of the joystick calls it.
    /// </summary>
    public sealed class JoystickPtz
    {
        /// <summary>The value of a point of view hat (D-pad) at rest; a pressed one gives its direction clockwise from up, in hundredths of a degree.</summary>
        public const int HatAtRest = -1;

        private readonly Action<string> send;
        private NetworkCommand? current;

        /// <param name="send">Sends a <see cref="NetworkCommand"/> to the camera window.</param>
        public JoystickPtz(Action<string> send)
        {
            this.send = send ?? throw new ArgumentNullException(nameof(send));
        }

        /// <param name="right">Positive: right, negative: left, 0: the stick (or the wheel) is in the middle.</param>
        /// <param name="up">Positive: up (the stick is pushed forward), negative: down, 0: the stick is in the middle.</param>
        /// <param name="hat">The D-pad, used while the stick is in the middle: a steering wheel has no other way to tilt the camera.</param>
        public void Update(int right, int up, int hat = HatAtRest)
        {
            if (right == 0 && up == 0 && hat >= 0 && hat < 36000)
            {
                var direction = (hat + 2250) / 4500 % 8; // 0: up, 2: right, 4: down, 6: left, the odd ones are between them.
                right = direction == 0 || direction == 4 ? 0 : direction < 4 ? 1 : -1;
                up = direction == 2 || direction == 6 ? 0 : direction > 2 && direction < 6 ? -1 : 1;
            }

            var command = GetCommand(Math.Sign(right), Math.Sign(up));
            if (command == current)
            {
                return;
            }

            current = command;
            if (command.HasValue)
            {
                send(command.Value.ToString());
            }
            else
            {
                send(NetworkCommand.StopPanAndTilt.ToString());
            }
        }

        private static NetworkCommand? GetCommand(int right, int up)
        {
            if (up > 0)
            {
                return right > 0 ? NetworkCommand.PanToEastAndTiltToNorth : right < 0 ? NetworkCommand.PanToWestAndTiltToNorth : NetworkCommand.TiltToNorth;
            }
            if (up < 0)
            {
                return right > 0 ? NetworkCommand.PanToEastAndTiltToSouth : right < 0 ? NetworkCommand.PanToWestAndTiltToSouth : NetworkCommand.TiltToSouth;
            }
            return right > 0 ? NetworkCommand.PanToEast : right < 0 ? NetworkCommand.PanToWest : (NetworkCommand?)null;
        }
    }
}
