using Database.Interfaces;
using Database.Models;
using Mtf.Database;
using System;

namespace Database.Repositories;

public sealed class VideoSourceRepository : BaseRepository<VideoSource, int>, IVideoSourceRepository
{
    public VideoSourceRepository() : base(Database.Services.DatabaseInitializer.ConnectionString) { }
    public Tuple<string, string> SelectVideoSourceInfo(long? videoSourceId)
    {
        if (!videoSourceId.HasValue)
        {
            return null;
        }
        dynamic info = QuerySingleOrDefaultWithDynamic("VideoSource.SelectVideoSourceAndAgentInfo", new { Id = videoSourceId.Value } );
        return info == null ? null : new Tuple<string, string>(info.ServerIp, info.Name); // Null: the video source does not exist any more.
    }

    public Tuple<Agent, VideoSource> SelectVideoSourceAndAgentInfoByName(string serverIp, string videoSourceName)
    {
        dynamic info = QuerySingleOrDefaultWithDynamic("VideoSource.SelectVideoSourceAndAgentInfoByName", new { ServerIp = serverIp, VideoSourceName = videoSourceName });
        if (info == null)
        {
            return new Tuple<Agent, VideoSource>(null, null);
        }
        return new Tuple<Agent, VideoSource>(
            new Agent
            {
                Id = info.AgentId,
                ServerIp = info.ServerIp,
                AgentPort = info.AgentPort,
                VncServerPort = info.VncServerPort
            },
            new VideoSource
            {
                Id = info.VideoSourceId,
                AgentId = info.AgentId,
                Name = info.VideoSourceName,
                Port = info.VideoSourcePort
            });
    }
}
