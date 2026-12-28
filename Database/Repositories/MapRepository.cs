using Database.Interfaces;
using Database.Models;
using Mtf.Database;

namespace Database.Repositories;

public sealed class MapRepository : BaseRepository<Map, int>, IMapRepository
{
    public MapRepository() : base(Database.Services.DatabaseInitializer.ConnectionString) { }

    public byte[] SelectModel(int mapId)
    {
        return ExecuteScalar<byte[]>("Map.SelectModel", new { Id = mapId });
    }

    public void UpdateModel(int mapId, byte[] model)
    {
        if (model == null)
        {
            // A null parameter has no binary type.
            Execute("Map.DeleteModel", new { Id = mapId });
        }
        else
        {
            Execute("Map.UpdateModel", new { Id = mapId, Model = model });
        }
    }
}
