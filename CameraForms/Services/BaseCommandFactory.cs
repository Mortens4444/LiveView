using CameraForms.Interfaces;
using CameraForms.Network.Commands;
using LiveView.Core.Enums.Network;
using LiveView.Core.Interfaces;
using LiveView.Core.Services;
using LiveView.Core.Services.Pipe;
using Mtf.MessageBoxes;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace CameraForms.Services
{
    public abstract class BaseCommandFactory : IBaseCommandFactory
    {
        protected Dictionary<string, Func<ICommand>> CommandMap { get; private set; }

        /// <summary>LiveView sends these to every client. A camera window shows its camera with the permissions of the user who opened it.</summary>
        private static readonly string[] IgnoredMessages = { NetworkCommand.UserLoggedIn.ToString(), NetworkCommand.UserLoggedOut.ToString() };

        private readonly Kbd300APtz kbd300APtz;
        private readonly BackgroundMessageBox messageBox = new BackgroundMessageBox();
        private readonly bool hasPresets;

        /// <summary>The camera got a move and no stop yet.</summary>
        private volatile bool panningOrTilting;
        private volatile bool zooming;

        /// <param name="goToPreset">Moves the camera to the preset with the given number (KBD300A); null: the presets are not supported.</param>
        protected BaseCommandFactory(Dictionary<string, Func<ICommand>> commandMap, Action<int> goToPreset = null)
        {
            CommandMap = commandMap;
            hasPresets = goToPreset != null;
            kbd300APtz = new Kbd300APtz(ExecuteCommands, goToPreset == null ? (Action<int>)null : presetNumber =>
            {
                panningOrTilting = zooming = false; // A stop would end the way to the preset.
                goToPreset(presetNumber);
            });
        }

        /// <summary>Executes a message of the KBD300A; returns false when it is not a PTZ command.</summary>
        public bool ExecuteKbd300AMessage(string message)
        {
            try
            {
                return kbd300APtz.Execute(message);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Execution of a KBD300A message failed: {ex}.");
                // In the background: the thread of the keyboard receives the stop of the camera too, it must not wait for the user.
                messageBox.Show(() => DebugErrorBox.Show(ex));
                return true;
            }
        }

        /// <summary>
        /// Stops a camera that is still moving, because its window is closed while the button or the joystick is held: the stop would not arrive any more.
        /// It has to be called before the camera is disconnected.
        /// </summary>
        public void StopMovingCamera()
        {
            if (panningOrTilting)
            {
                Stop(NetworkCommand.StopPanAndTilt);
            }
            if (zooming)
            {
                Stop(NetworkCommand.StopZoom);
            }
        }

        private void Stop(NetworkCommand command)
        {
            try
            {
                ExecuteCommands(command.ToString());
            }
            catch (Exception ex)
            {
                // The window has to be closed even if the camera cannot be reached any more.
                Console.Error.WriteLine($"{command} of a camera failed at the closing of its window: {ex}.");
            }
        }

        private void FollowMoves(string commandName)
        {
            if (!Enum.TryParse(commandName, out NetworkCommand command))
            {
                return;
            }

            switch (command)
            {
                case NetworkCommand.PanToEast:
                case NetworkCommand.PanToWest:
                case NetworkCommand.TiltToNorth:
                case NetworkCommand.TiltToSouth:
                case NetworkCommand.PanToEastAndTiltToNorth:
                case NetworkCommand.PanToEastAndTiltToSouth:
                case NetworkCommand.PanToWestAndTiltToNorth:
                case NetworkCommand.PanToWestAndTiltToSouth:
                    panningOrTilting = true;
                    break;
                case NetworkCommand.ZoomIn:
                case NetworkCommand.ZoomOut:
                    zooming = true;
                    break;
                case NetworkCommand.StopPanAndTilt:
                    panningOrTilting = false;
                    break;
                case NetworkCommand.StopZoom:
                    zooming = false;
                    break;
                case NetworkCommand.MoveToPresetZero:
                    if (hasPresets)
                    {
                        panningOrTilting = zooming = false;
                    }
                    break;
            }
        }

        private void ExecuteCommands(string messages)
        {
            foreach (var command in CreateCommands(messages))
            {
                command.Execute();
            }
        }

        public ReadOnlyCollection<ICommand> CreateCommands(string messages)
        {
            if (String.IsNullOrEmpty(messages))
            {
                return new ReadOnlyCollection<ICommand>(new List<ICommand>());
            }

            var result = new List<ICommand>();
            var allMessages = messages.Split(new[] { Environment.NewLine }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var message in allMessages)
            {
                var match = CommandMap.FirstOrDefault(x => message.StartsWith(x.Key, StringComparison.InvariantCulture));
                if (!String.IsNullOrEmpty(match.Key))
                {
                    // Before the execution: a message that closes the window may come after the move.
                    FollowMoves(match.Key);
                    result.Add(match.Value());
                }
                else if (!IgnoredMessages.Any(ignored => message.StartsWith(ignored, StringComparison.Ordinal)))
                {
                    result.Add(new ShowErrorCommand(message));
                }
            }
            return new ReadOnlyCollection<ICommand>(result);
        }
    }
}
