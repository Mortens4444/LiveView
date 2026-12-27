using LiveView.Core.Enums.Network;
using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace LiveView.Core.Services.Pipe
{
    /// <summary>
    /// Turns the messages of a Pelco KBD300A keyboard (ASCII protocol) into PTZ commands: 32La and ~La (start and stop panning left; R: right, U: up, D: down),
    /// sa (stop), Ta and ~Ta (zoom in), Wa and ~Wa (zoom out), 2\a (go to preset 2), 1pa (start or stop pattern 1). The speed is not used: the custom commands of the cameras have none.
    /// 2#a (select camera 2) needs no action: it comes on the pipe of the selected camera (see <see cref="KBD300ASimulatorServer"/>).
    /// The focus (Na, Fa) and iris (Oa, Ca) buttons are known, but they do nothing: the cameras have no custom commands for them.
    /// </summary>
    public sealed class Kbd300APtz
    {
        private static readonly Regex MessageFormat = new Regex(@"^(?<stop>~?)(?<value>[0-9]*)(?<command>[LRUDTWNFOCsp#\\])a$", RegexOptions.CultureInvariant);

        private readonly Action<string> send;
        private readonly Action<int> goToPreset;
        private readonly Action<int> togglePattern;
        private readonly JoystickPtz direction;
        private readonly object executeLock = new object();
        private int right;
        private int up;

        /// <param name="send">Sends a <see cref="NetworkCommand"/> to the camera window.</param>
        /// <param name="goToPreset">Moves the camera to the preset with the given number; null: the presets are not supported.</param>
        /// <param name="togglePattern">Starts the pattern with the given number, or stops it when it is running; null: the patterns are not supported.</param>
        public Kbd300APtz(Action<string> send, Action<int> goToPreset, Action<int> togglePattern = null)
        {
            this.send = send ?? throw new ArgumentNullException(nameof(send));
            this.goToPreset = goToPreset;
            this.togglePattern = togglePattern;
            direction = new JoystickPtz(send);
        }

        /// <summary>Returns false when the message is not a PTZ command (or the selection of the camera).</summary>
        public bool Execute(string message)
        {
            lock (executeLock)
            {
                return ExecuteMessage(message);
            }
        }

        private bool ExecuteMessage(string message)
        {
            var match = MessageFormat.Match(message ?? String.Empty);
            if (!match.Success)
            {
                return false;
            }

            var start = match.Groups["stop"].Length == 0;
            switch (match.Groups["command"].Value)
            {
                case "L":
                    Move(start ? -1 : 0, up);
                    return true;
                case "R":
                    Move(start ? 1 : 0, up);
                    return true;
                case "U":
                    Move(right, start ? 1 : 0);
                    return true;
                case "D":
                    Move(right, start ? -1 : 0);
                    return true;
                case "s":
                    Move(0, 0);
                    return true;
                case "T":
                    send((start ? NetworkCommand.ZoomIn : NetworkCommand.StopZoom).ToString());
                    return true;
                case "W":
                    send((start ? NetworkCommand.ZoomOut : NetworkCommand.StopZoom).ToString());
                    return true;
                case "N":
                case "F":
                case "O":
                case "C":
                    return true;
                case "#":
                    return start && match.Groups["value"].Length > 0;
                default:
                    var execute = match.Groups["command"].Value == "p" ? togglePattern : goToPreset;
                    if (execute == null || !start || !Int32.TryParse(match.Groups["value"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
                    {
                        return false;
                    }
                    execute(number);
                    return true;
            }
        }

        private void Move(int newRight, int newUp)
        {
            right = newRight;
            up = newUp;
            direction.Update(right, up);
        }
    }
}
