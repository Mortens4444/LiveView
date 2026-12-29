using Mtf.Extensions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Sockets;

namespace LiveView.Services.Calls
{
    /// <summary>A phone that is connected, and can take part in a video call.</summary>
    public sealed record CallablePhone(Socket Socket, string Name)
    {
        public override string ToString()
        {
            return Name;
        }

        /// <summary>The address of the phone and the name of its (first) camera, as the Control Center shows it.</summary>
        public static IReadOnlyList<CallablePhone> GetConnected()
        {
            var result = new List<CallablePhone>();
            foreach (var agent in Globals.Agents)
            {
                if (Globals.AgentInfos.TryGetValue(agent.Key, out var info) && info.CanBeCalled)
                {
                    var cameraName = Globals.VideoCaptureSources.TryGetValue(agent.Value, out var cameras) ? cameras.Keys.FirstOrDefault() : null;
                    var address = agent.Key.GetIpAddressFromEndPoint();
                    result.Add(new CallablePhone(agent.Value, String.IsNullOrEmpty(cameraName) ? address : $"{address} - {cameraName}"));
                }
            }

            return result;
        }
    }
}
