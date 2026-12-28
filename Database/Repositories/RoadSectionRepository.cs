using Database.Interfaces;
using Database.Models;
using Mtf.Database;

namespace Database.Repositories;

public sealed class RoadSectionRepository : BaseRepository<RoadSection, int>, IRoadSectionRepository
{
    public RoadSectionRepository() : base(Database.Services.DatabaseInitializer.ConnectionString) { /* no-op */ }
}
