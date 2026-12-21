using Database.Interfaces;
using Database.Models;
using Mtf.Database;

namespace Database.Repositories;

public sealed class RecorderRepository : BaseRepository<Recorder, int>, IRecorderRepository
{
    public RecorderRepository() : base(Database.Services.DatabaseInitializer.ConnectionString) { }
}
