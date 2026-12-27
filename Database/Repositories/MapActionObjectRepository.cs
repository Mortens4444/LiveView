using Database.Interfaces;
using Database.Models;
using Mtf.Database;
using Mtf.Database.Interfaces;
using System;
using System.Collections.Generic;

namespace Database.Repositories;

public sealed class MapActionObjectRepository : BaseRepository<MapActionObject, int>, IMapActionObjectRepository
{
    public MapActionObjectRepository() : base(Database.Services.DatabaseInitializer.ConnectionString) { /* no-op */ }

    public void DeleteByKey(MapActionObject key)
    {
        if (key == null)
        {
            throw new ArgumentNullException(nameof(key));
        }

        Execute("MapActionObject.DeleteMapActionObject", new { key.MapId, key.ActionObjectId });
    }

    public MapActionObject SelectByKey(MapActionObject key)
    {
        return key == null ? null : QuerySingleOrDefault("MapActionObject.SelectMapActionObject", new { key.MapId, key.ActionObjectId });
    }

    IEnumerable<MapActionObject> IRepositoryWithCompositeKey<MapActionObject, MapActionObject>.SelectAll()
    {
        return SelectAll();
    }
}
