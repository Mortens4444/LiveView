using Database.Models;
using Mtf.Database.Interfaces;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Database.Interfaces;

public interface ICameraRepository : IRepository<Camera, int>
{
    void DeleteCamerasOfVideoServer(long videoServerId);

    string SelectCameraName(long cameraId);

    ReadOnlyCollection<Camera> SelectGroupCameras(long groupId, long userEventId);

    ReadOnlyCollection<Camera> SelectMotionTriggeredCameras();

    Camera Select(GridCamera gridCamera);

    /// <summary>The ones of the given cameras that cannot be deleted, because saved images or read license plates belong to them.</summary>
    ReadOnlyCollection<Camera> SelectCamerasWithSavedData(IEnumerable<int> cameraIds);
}