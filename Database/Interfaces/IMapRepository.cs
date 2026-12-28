using Database.Models;
using Mtf.Database.Interfaces;

namespace Database.Interfaces;

public interface IMapRepository : IRepository<Map, int>
{
    /// <summary>The 3D model (glb) of the map, null when it has none.</summary>
    byte[] SelectModel(int mapId);

    /// <summary>Stores the 3D model of the map; null deletes it. Insert and Update do not change the model.</summary>
    void UpdateModel(int mapId, byte[] model);
}
