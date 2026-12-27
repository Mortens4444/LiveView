using Database.Interfaces;
using Database.Models;
using LiveView.Dto;
using LiveView.Extensions;
using Mtf.Extensions;
using Mtf.Network.Services;
using System;
using System.Linq;

namespace LiveView.Services
{
    /// <summary>Finds the stored video source (it is stored when its agent sends its sources) of one that a connected agent offers.</summary>
    public static class VideoSourceFinder
    {
        /// <returns>The id in the VideoSources table, null when it is not stored.</returns>
        public static int? GetId(VideoSourceDto videoSource, IVideoSourceRepository videoSourceRepository)
        {
            return Find(videoSource, videoSourceRepository)?.Item2.Id;
        }

        /// <returns>The stored agent and video source, null when it is not stored.</returns>
        public static Tuple<Database.Models.Agent, VideoSource> Find(VideoSourceDto videoSource, IVideoSourceRepository videoSourceRepository)
        {
            // The agent is stored with the address of its connection, see VideoCaptureSourcesResponseReceivedCommand.
            var connectionAddress = videoSource.Socket.GetRemoteEndPointOrNull()?.GetEndPointInfo(NetUtils.GetLocalIPAddresses).GetIpAddressFromEndPoint();
            return new[] { connectionAddress, videoSource.Agent?.ServerIp }
                .Where(serverIp => !String.IsNullOrEmpty(serverIp))
                .Distinct()
                .Select(serverIp => videoSourceRepository.SelectVideoSourceAndAgentInfoByName(serverIp, videoSource.Name))
                .FirstOrDefault(found => found?.Item2 != null);
        }
    }
}
