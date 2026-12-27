using LiveView.Core.Interfaces;
using LiveView.Models.Dependencies;
using Microsoft.Extensions.Logging;
using Mtf.Extensions;
using Mtf.Network.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Sockets;

namespace LiveView.Network.Commands
{
    public class VideoCaptureSourcesResponseReceivedCommand : ICommand
    {
        private readonly string cameraServers;
        private readonly Socket agentSocket;
        private readonly MainPresenterDependencies mainPresenterDependencies;

        public VideoCaptureSourcesResponseReceivedCommand(string cameraServers, Socket agentSocket, MainPresenterDependencies mainPresenterDependencies)
        {
            this.cameraServers = cameraServers;
            this.agentSocket = agentSocket;
            this.mainPresenterDependencies = mainPresenterDependencies;
        }

        public void Execute()
        {
            var videoCaptureSources = Parse(cameraServers);
            Globals.VideoCaptureSources[agentSocket] = videoCaptureSources;

            var localEndPointInfo = agentSocket.RemoteEndPoint?.GetEndPointInfo(NetUtils.GetLocalIPAddresses);
            UpdateVideoCaptureSources(videoCaptureSources, localEndPointInfo);
        }

        /// <summary>The names and the end points of the video sources, from "name=end point;name=end point". It is empty for an agent without cameras.</summary>
        public static Dictionary<string, string> Parse(string cameraServers)
        {
            var result = new Dictionary<string, string>();
            foreach (var cameraServer in (cameraServers ?? String.Empty).Split(';'))
            {
                // The name of a camera may contain an equals sign, the end point cannot.
                var separatorIndex = cameraServer.LastIndexOf('=');
                if (separatorIndex > 0)
                {
                    result[cameraServer.Substring(0, separatorIndex)] = cameraServer.Substring(separatorIndex + 1);
                }
            }

            return result;
        }

        private void UpdateVideoCaptureSources(Dictionary<string, string> videoCaptureSources, string localEndPointInfo)
        {
            if (videoCaptureSources.Count > 0)
            {
                var videoSources = mainPresenterDependencies.VideoSourceRepository.SelectAll();
                var agent = mainPresenterDependencies.AgentRepository.SelectWhere(new { ServerIp = localEndPointInfo.GetIpAddressFromEndPoint() }).FirstOrDefault();
                if (agent == null)
                {
                    mainPresenterDependencies.Logger.LogWarning($"The video sources of the agent {localEndPointInfo} are not stored, the agent is not in the database.");
                    return;
                }

                var relevantVideoSources = videoSources.Where(videoSource => videoSource.AgentId == agent.Id).ToList();

                foreach (var videoCaptureSource in videoCaptureSources)
                {
                    long videoSourceId;
                    var foundVideoSource = relevantVideoSources.FirstOrDefault(vs => vs.Name == videoCaptureSource.Key);
                    var videoSource = new Database.Models.VideoSource
                    {
                        AgentId = agent.Id,
                        Name = videoCaptureSource.Key,
                        Port = videoCaptureSource.Value.GetPortFromEndPoint()
                    };
                    if (foundVideoSource != null)
                    {
                        videoSource.Id = foundVideoSource.Id;
                        videoSourceId = foundVideoSource.Id;
                        mainPresenterDependencies.VideoSourceRepository.Update(videoSource);
                    }
                    else
                    {
                        mainPresenterDependencies.VideoSourceRepository.Insert(videoSource);
                    }
                }
            }
        }
    }
}
