using Database.Enums;
using LiveView.Core.Enums.Network;
using Mtf.Permissions.Enums;
using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace LiveView.Core.Services.Pipe
{
    /// <summary>
    /// Turns the messages of a Pelco KBD300A keyboard (ASCII protocol) into PTZ commands: 32La and ~La (start and stop panning left; R: right, U: up, D: down),
    /// sa (stop everything), Ta and ~Ta (zoom in), Wa and ~Wa (zoom out), 2\a (go to preset 2), 1pa (start or stop pattern 1). The speed is not used: the custom commands of the cameras have none.
    /// A stop ends only its own move: ~La does nothing while the camera turns to the right, and nothing is sent to a camera that was not moved by the keyboard.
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
        private int zoom;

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

        /// <summary>
        /// Whether the user may send the message: the same permissions as for the PTZ buttons of the Control Center. Everybody may send a stop (it ends only what the keyboard
        /// has started, and a camera must not go on turning because the user has logged out) and the messages that move nothing.
        /// </summary>
        /// <param name="has">Whether the user has the permission.</param>
        public static bool MayUse(string message, Func<CameraManagementPermissions, bool> has)
        {
            if (has == null)
            {
                throw new ArgumentNullException(nameof(has));
            }

            var match = MessageFormat.Match(message ?? String.Empty);
            if (!match.Success || match.Groups["stop"].Length > 0)
            {
                return true;
            }

            switch (match.Groups["command"].Value)
            {
                case "L":
                case "R":
                    return PtzPermission.MayUse(CameraFunctionType.PTZ_Left, has);
                case "U":
                case "D":
                    return PtzPermission.MayUse(CameraFunctionType.PTZ_Up, has);
                case "T":
                    return PtzPermission.MayUse(CameraFunctionType.PTZ_Zoom_In, has);
                case "W":
                    return PtzPermission.MayUse(CameraFunctionType.PTZ_Zoom_Out, has);
                case "\\":
                    return has(CameraManagementPermissions.Preset);
                case "p":
                    return has(CameraManagementPermissions.Pattern);
                default:
                    return true;
            }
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
                    Move(start ? -1 : Math.Max(right, 0), up);
                    return true;
                case "R":
                    Move(start ? 1 : Math.Min(right, 0), up);
                    return true;
                case "U":
                    Move(right, start ? 1 : Math.Min(up, 0));
                    return true;
                case "D":
                    Move(right, start ? -1 : Math.Max(up, 0));
                    return true;
                case "s":
                    Move(0, 0);
                    Zoom(0);
                    return true;
                case "T":
                    Zoom(start ? 1 : Math.Min(zoom, 0));
                    return true;
                case "W":
                    Zoom(start ? -1 : Math.Max(zoom, 0));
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

        private void Zoom(int newZoom)
        {
            if (newZoom == zoom)
            {
                return;
            }

            zoom = newZoom;
            send((zoom > 0 ? NetworkCommand.ZoomIn : zoom < 0 ? NetworkCommand.ZoomOut : NetworkCommand.StopZoom).ToString());
        }
    }
}
