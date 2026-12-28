using Database.Interfaces;
using Database.Models;
using Mtf.Database;

namespace Database.Repositories;

public sealed class SpeedViolationRepository : BaseRepository<SpeedViolation, int>, ISpeedViolationRepository
{
    public SpeedViolationRepository() : base(Database.Services.DatabaseInitializer.ConnectionString) { /* no-op */ }
}
