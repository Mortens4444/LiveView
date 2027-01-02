using LiveView.Core;
using LiveView.Core.Dto;
using LiveView.Core.Services;
using LiveView.Dto;
using LiveView.Forms;
using LiveView.Services.Calls;
using LiveView.Services.Voice;
using Mtf.Extensions;
using Mtf.HardwareKey.Interfaces;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.Sockets;
using NetworkServer = Mtf.Network.Server;

namespace LiveView
{
    public static class Globals
    {
        public readonly static ObservableDictionary<Socket, Dictionary<string, string>> VideoCaptureSources = new ObservableDictionary<Socket, Dictionary<string, string>>();

        public readonly static ConcurrentDictionary<string, int> CameraProcesses = new ConcurrentDictionary<string, int>(); // Agent IP address:port, Camera process Id

        public readonly static ConcurrentDictionary<string, SequenceProcessInfo> SequenceProcesses = new ConcurrentDictionary<string, SequenceProcessInfo>();

        public readonly static ConcurrentDictionary<Socket, CameraProcessInfo> CameraProcessInfo = new ConcurrentDictionary<Socket, CameraProcessInfo>();

        public static ObservableDictionary<string, Socket> Agents { get; } = new ObservableDictionary<string, Socket>(); // Agent IP address:port, Agent socket

        public readonly static ConcurrentDictionary<string, DateTimeOffset> AgentPingTimes = new ConcurrentDictionary<string, DateTimeOffset>(); // Agent IP address:port, last ping time

        public readonly static ConcurrentDictionary<string, AgentInfo> AgentInfos = new ConcurrentDictionary<string, AgentInfo>(); // Agent IP address:port, what the agent sent about itself

        /// <summary>
        /// The VNC passwords the agents sent when they registered (in memory only), by <see cref="GetVncPasswordKey"/>.
        /// </summary>
        public readonly static ConcurrentDictionary<string, string> AgentVncPasswords = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The open windows of the VNC client, and the computers they show (IP address or host name:port).</summary>
        public readonly static ConcurrentDictionary<VncClientForm, string> VncClients = new ConcurrentDictionary<VncClientForm, string>();

        public static string GetVncPasswordKey(string ipAddress, ushort vncServerPort) => $"{ipAddress?.Trim()}:{vncServerPort}";

        /// <summary>The port of the sound of a VNC server; 0 when it shares none, or its agent is not connected to this LiveView.</summary>
        public static ushort GetVncSoundPort(string ipAddress, ushort vncServerPort)
        {
            var key = GetVncPasswordKey(ipAddress, vncServerPort);
            return AgentInfos.FirstOrDefault(agent => String.Equals(GetVncPasswordKey(agent.Key.GetIpAddressFromEndPoint(), agent.Value.VncServerPort), key, StringComparison.OrdinalIgnoreCase)).Value?.VncSoundPort ?? 0;
        }

        /// <summary>The permissions of a group or the properties of a camera were changed: what is shown now (e.g. the pictures on the map) may be out of date.</summary>
        public static event EventHandler CameraAccessChanged;

        public static void OnCameraAccessChanged() => CameraAccessChanged?.Invoke(null, EventArgs.Empty);

        /// <summary>The general options were saved.</summary>
        public static event EventHandler GeneralOptionsChanged;

        public static void OnGeneralOptionsChanged() => GeneralOptionsChanged?.Invoke(null, EventArgs.Empty);

        /// <summary>A sequence or a template was created, changed or deleted: the lists of the Control Center are read again.</summary>
        public static event EventHandler SequencesOrTemplatesChanged;

        public static void OnSequencesOrTemplatesChanged() => SequencesOrTemplatesChanged?.Invoke(null, EventArgs.Empty);

        /// <summary>A user event was created, changed or deleted: the list of the main window is read again.</summary>
        public static event EventHandler UserEventsChanged;

        public static void OnUserEventsChanged() => UserEventsChanged?.Invoke(null, EventArgs.Empty);

        public static string Uptime { get; set; }

        public static string SystemUptime { get; set; }

        public static string Day { get; set; }

        public static string Days { get; set; }

        public static string DatabaseLabel { get; set; }

        public static string DatabaseUsageLabel { get; set; }

        public static string NotAccessible { get; set; }

        public static ISltHardwareKey HardwareKey { get; set; }

        public static ControlCenter ControlCenter { get; set; }

        public static DisplayDto FullScreenDisplay { get; set; }
       
        public static NetworkServer Server { get; set; }

        /// <summary>Plays the speech of the phones.</summary>
        public static VoiceReceiver VoiceReceiver { get; set; }

        /// <summary>The video calls with the phones.</summary>
        public static PhoneCalls PhoneCalls { get; set; }

        /// <summary>False when the server could not be started (its port is in use): the agents cannot connect.</summary>
        public static bool IsServerStarted { get; set; }

        /// <summary>
        /// Sends a message to a camera window, a sequence or a phone. Each of them may stop at any time, and its connection is known for a moment after that:
        /// there is nobody to tell anything then, which is not an error.
        /// </summary>
        /// <returns>False when it could not be sent.</returns>
        public static bool SendMessage(Socket client, string message)
        {
            try
            {
                return Server?.SendMessageToClient(client, message, true) ?? false;
            }
            catch (Exception ex) when (ex is SocketException || ex is ObjectDisposedException || ex is InvalidOperationException)
            {
                return false;
            }
        }

        /// <summary>A camera window has closed itself. When an agent started it, there is nothing to stop on the computer of that agent any more.</summary>
        public static void RemoveCamera(Socket cameraSocket)
        {
            if (!CameraProcessInfo.TryRemove(cameraSocket, out var camera))
            {
                return;
            }

            var cameraIpAddress = camera.LocalEndPoint.GetIpAddressFromEndPoint();
            foreach (var cameraProcess in CameraProcesses)
            {
                if (cameraProcess.Value == camera.ProcessId && cameraProcess.Key.GetIpAddressFromEndPoint() == cameraIpAddress)
                {
                    CameraProcesses.TryRemove(cameraProcess);
                }
            }
        }

        public static void RemoveAgent(string hostInfo)
        {
            if (hostInfo == null)
            {
                return;
            }

            if (Agents.TryGetValue(hostInfo, out var agentSocket))
            {
                // The video sources first: the lists of the forms are refreshed when the agents change.
                VideoCaptureSources.Remove(agentSocket);
                Agents.Remove(hostInfo);

                for (int i = DisplayManager.RemoteDisplays.Count - 1; i >= 0; i--)
                {
                    if (DisplayManager.RemoteDisplays[i].AgentSocket == agentSocket) //if (DisplayManager.RemoteDisplays[i].Host == hostInfo)
                    {
                        DisplayManager.RemoteDisplays.RemoveAt(i);
                    }
                }
            }

            // At the end: if something failed above, the agent is removed again at the next check (see MainPresenter).
            AgentInfos.TryRemove(hostInfo, out _);
            AgentPingTimes.TryRemove(hostInfo, out _);
        }
    }
}
