using Database.Interfaces;
using Database.Models;
using Mtf.Database;

namespace Database.Repositories;

public sealed class ReadLicensePlateRepository : BaseRepository<ReadLicensePlate, int>, IReadLicensePlateRepository
{
    public ReadLicensePlateRepository() : base(Database.Services.DatabaseInitializer.ConnectionString) { /* no-op */ }
}
