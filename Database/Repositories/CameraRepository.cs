using Database.Interfaces;
using Database.Models;
using Mtf.Database;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Database.Repositories;

public sealed class CameraRepository : BaseRepository<Camera, int>, ICameraRepository
{
    public CameraRepository() : base(Database.Services.DatabaseInitializer.ConnectionString) { }
    public void DeleteCamerasOfVideoServer(long videoServerId)
    {
        Execute("Camera.DeleteCamerasOfServer", new { VideoServerId = videoServerId });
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

    public ReadOnlyCollection<Camera> SelectCamerasWithSavedData(IEnumerable<int> cameraIds)
    {
        return Query("Camera.SelectCamerasWithSavedData", new { Ids = cameraIds });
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
