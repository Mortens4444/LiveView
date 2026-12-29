using Database.Enums;
using Database.Interfaces;
using Database.Models;

namespace LiveView.WebApi.Services
{
    /// <summary>Where the video source (e.g. a webcam) of an agent sends its picture.</summary>
    public sealed record AgentVideoSource(string ServerIp, int Port)
    {
        /// <summary>The video source that the camera shows; null when the camera shows something else, or no agent has registered its video source.</summary>
        public static AgentVideoSource? Find(Camera camera, IVideoSourceRepository videoSourceRepository)
        {
            if (camera.FullscreenMode != CameraMode.VideoSource)
            {
                return null;
            }

            var name = camera.VideoSourceId.HasValue ? videoSourceRepository.SelectVideoSourceInfo(camera.VideoSourceId) : ParseName(camera.StreamUrl);
            var registered = name == null ? null : videoSourceRepository.SelectVideoSourceAndAgentInfoByName(name.Item1, name.Item2);
            return registered?.Item1 == null || registered.Item2 == null ? null : new AgentVideoSource(registered.Item1.ServerIp, registered.Item2.Port);
        }

        /// <summary>"address of the agent|name of the video source". A wrong one may not spoil the list of the other cameras: it is null.</summary>
        private static Tuple<string, string>? ParseName(string? streamUrl)
        {
            var parts = streamUrl?.Split('|');
            return parts?.Length == 2 ? Tuple.Create(parts[0], parts[1]) : null;
        }
    }
}
