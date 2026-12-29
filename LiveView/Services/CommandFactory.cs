using LiveView.Core.Enums.Network;
using LiveView.Core.Interfaces;
using LiveView.Models.Dependencies;
using LiveView.Network.Commands;
using Mtf.MessageBoxes;
using System;
using System.Collections.Generic;
using System.Net.Sockets;

namespace LiveView.Services
{
    public static class CommandFactory
    {
        private static readonly char[] lineSeparators = new[] { '\r', '\n' };

        public static List<ICommand> Create(byte[] data, Socket socket, MainPresenterDependencies dependencies)
        {
            var result = new List<ICommand>();
            var messages = $"{Globals.Server?.Encoding.GetString(data)}";
            var allMessages = messages.Split(lineSeparators, StringSplitOptions.RemoveEmptyEntries);
            foreach (var message in allMessages)
            {
                var messageParts = message.Split('|');

                if (message.StartsWith($"{NetworkCommand.RegisterAgent}|"))
                {
                    // The fifth part (the encrypted VNC password), the sixth one (the addresses of the screen cameras) and the seventh one (the port of the VNC sound) are sent by the newer Windows agents only, the eighth one by the phones that can be called.
                    result.Add(new RegisterAgentCommand(messageParts[1], messageParts[2], messageParts[3], messageParts.Length > 4 ? messageParts[4] : null, messageParts.Length > 5 ? messageParts[5] : null, messageParts.Length > 6 ? messageParts[6] : null, socket, dependencies)
                    {
                        CanBeCalled = messageParts.Length > 7 && messageParts[7] == RegisterAgentCommand.CallsCapability
                    });
                }
                else if (message.StartsWith($"{NetworkCommand.UnregisterAgent}|"))
                {
                    result.Add(new UnregisterAgentCommand(messageParts[1]));
                }
                else if (message.StartsWith($"{NetworkCommand.RegisterDisplay}|"))
                {
                    result.Add(new RegisterDisplayCommand(messageParts[1], messageParts[2], socket, dependencies));
                }
                else if (message.StartsWith($"{NetworkCommand.UnregisterDisplay}|"))
                {
                    result.Add(new UnregisterDisplayCommand(messageParts[1]));
                }
                else if (message.StartsWith($"{NetworkCommand.SendCameraProcessId}|"))
                {
                    result.Add(new SendCameraProcessIdCommand(messageParts[1], socket));
                }
                else if (message.StartsWith($"{NetworkCommand.RegisterSequence}|"))
                {
                    result.Add(new RegisterSequenceCommand(messageParts[1], messageParts[2], messageParts[3], messageParts[4], messageParts[5], messageParts[6], messageParts[7], socket, dependencies));
                }
                else if (message.StartsWith($"{NetworkCommand. UnregisterSequence}|"))
                {
                    result.Add(new UnregisterSequenceCommand(messageParts[1], messageParts[2], messageParts[3], socket));
                }
                else if (message.StartsWith($"{NetworkCommand.AgentDisconnected}|"))
                {
                    result.Add(new AgentDisconnectedCommand(messageParts[1], messageParts[2], dependencies));
                }
                else if (message.StartsWith($"{NetworkCommand.VideoCaptureSourcesResponse}|"))
                {
                    result.Add(new VideoCaptureSourcesResponseReceivedCommand(messageParts[1], socket, dependencies));
                }
                else if (message.StartsWith($"{NetworkCommand.RegisterCamera}"))
                {
                    result.Add(new RegisterCameraCommand(messageParts[1], messageParts[2], messageParts[3], messageParts[4], messageParts[5], messageParts[6], socket));
                }
                else if (message.StartsWith($"{NetworkCommand.UnregisterCamera}"))
                {
                    result.Add(new UnregisterCameraCommand(socket));
                }
                else if (message.StartsWith($"{NetworkCommand.SecondsLeftFromGrid}|"))
                {
                    result.Add(new SecondsLeftFromGridCommand(messageParts[1], messageParts[2], socket));
                }
                else if (message.StartsWith($"{NetworkCommand.RegisterVideoSource}"))
                {
                    result.Add(new RegisterVideoSourceCommand(messageParts[1], messageParts[2], messageParts[3], messageParts[4], messageParts[5], messageParts[6], messageParts[7], socket));
                }
                else if (message.StartsWith(NetworkCommand.UnregisterVideoSource.ToString()))
                {
                    result.Add(new UnregisterVideoSourceCommand(socket));
                }
                else if (message.StartsWith($"{NetworkCommand.Ping}|"))
                {
                    result.Add(new PingReceivedCommand(messageParts[1]));
                }
                else if (message.StartsWith($"{NetworkCommand.VoiceStart}|"))
                {
                    result.Add(new VoiceStartCommand(messageParts[1], socket));
                }
                else if (message.StartsWith($"{NetworkCommand.VoiceData}|"))
                {
                    result.Add(new VoiceDataCommand(messageParts[1], messageParts[2], socket));
                }
                else if (message.StartsWith($"{NetworkCommand.VoiceStop}|"))
                {
                    result.Add(new VoiceStopCommand(socket));
                }
                else if (message.StartsWith($"{NetworkCommand.CallStart}|") || message.StartsWith($"{NetworkCommand.CallSound}|")
                    || message.StartsWith($"{NetworkCommand.CallPictureShown}|") || message.StartsWith($"{NetworkCommand.CallEnd}|"))
                {
                    result.Add(new PhoneCallCommand(messageParts, socket));
                }
                else
                {
                    DebugErrorBox.Show("Unknown message arrived", message);
                }
            }
            return result;
        }
    }
}
