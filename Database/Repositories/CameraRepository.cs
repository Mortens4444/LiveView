using Database.Interfaces;
using Database.Models;
using Mtf.Database;
using System.Collections.ObjectModel;

namespace Database.Repositories;

public sealed class CameraRepository : BaseRepository<Camera, int>, ICameraRepository
{
    public CameraRepository() : base(Database.Services.DatabaseInitializer.ConnectionString) { }
    public void DeleteCamerasOfVideoServer(long serverId)
    {
        Execute("Camera.DeleteCamerasOfServer", new { ServerId = serverId });
    }

    public string SelectCameraName(long cameraId)
    {
        return ExecuteScalar<string>("Camera.SelectCameraName", new { cid = cameraId });
    }

    public ReadOnlyCollection<Camera> SelectGroupCameras(long groupId, long userEventId)
    {
        return Query("Camera.SelectGroupCameras", new { GroupId = groupId, UserEventId = userEventId });
    }

    public ReadOnlyCollection<Camera> SelectMotionTriggeredCameras()
    {
        return Query("Camera.SelectMotionTriggeredCameras");
    }

    public Camera Select(GridCamera gridCamera)
    {
        if (gridCamera == null)
        {
            return null;
        }

        return gridCamera.CameraId.HasValue ? Select(gridCamera.CameraId.Value) : null;
    }
}
