using LiveView.Core;
using LiveView.Core.Dto;
using LiveView.Core.Services;
using LiveView.Dto;
using LiveView.Forms;
using Mtf.HardwareKey.Interfaces;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net.Sockets;
using NetworkServer = Mtf.Network.Server;

namespace LiveView
{
    public static class Globals
    {
        public readonly static ObservableDictionary<Socket, Dictionary<string, string>> VideoCaptureSources = new ObservableDictionary<Socket, Dictionary<string, string>>();

        public readonly static Dictionary<string, int> CameraProcesses = new Dictionary<string, int>(); // Agent IP address:port, Camera process Id

        public readonly static ConcurrentDictionary<string, SequenceProcessInfo> SequenceProcesses = new ConcurrentDictionary<string, SequenceProcessInfo>();

        public readonly static ConcurrentDictionary<Socket, CameraProcessInfo> CameraProcessInfo = new ConcurrentDictionary<Socket, CameraProcessInfo>();

        public static ObservableDictionary<string, Socket> Agents { get; } = new ObservableDictionary<string, Socket>(); // Agent IP address:port, Agent socket

        public readonly static ConcurrentDictionary<string, DateTimeOffset> AgentPingTimes = new ConcurrentDictionary<string, DateTimeOffset>(); // Agent IP address:port, last ping time

        /// <summary>
        /// The VNC passwords the agents sent when they registered (in memory only), by <see cref="GetVncPasswordKey"/>.
        /// </summary>
        public readonly static ConcurrentDictionary<string, string> AgentVncPasswords = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static string GetVncPasswordKey(string ipAddress, ushort vncServerPort) => $"{ipAddress?.Trim()}:{vncServerPort}";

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

        public static void RemoveAgent(string hostInfo)
        {
            var agentSocket = Agents[hostInfo];
            Agents.Remove(hostInfo);
            AgentPingTimes.TryRemove(hostInfo, out _);
            VideoCaptureSources.Remove(agentSocket);

            for (int i = DisplayManager.RemoteDisplays.Count - 1; i >= 0; i--)
            {
                if (DisplayManager.RemoteDisplays[i].AgentSocket == agentSocket) //if (DisplayManager.RemoteDisplays[i].Host == hostInfo)
                {
                    DisplayManager.RemoteDisplays.RemoveAt(i);
                }
            }
        }
    }
}
