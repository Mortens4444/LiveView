using CameraForms.Interfaces;
using CameraForms.Network.Commands;
using LiveView.Core.Enums.Network;
using LiveView.Core.Interfaces;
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

        /// <param name="goToPreset">Moves the camera to the preset with the given number (KBD300A); null: the presets are not supported.</param>
        protected BaseCommandFactory(Dictionary<string, Func<ICommand>> commandMap, Action<int> goToPreset = null)
        {
            CommandMap = commandMap;
            kbd300APtz = new Kbd300APtz(ExecuteCommands, goToPreset);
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
                DebugErrorBox.Show(ex);
                return true;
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
