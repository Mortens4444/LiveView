using Database.Interfaces;
using Database.Models;
using Mtf.Database;
using System.Collections.ObjectModel;

namespace Database.Repositories;

public sealed class OperationRepository : BaseRepository<Operation, int>, IOperationRepository
{
    public OperationRepository() : base(Database.Services.DatabaseInitializer.ConnectionString) { }
    public bool HasAnyRow()
    {
        return ExecuteScalar<int>("Operation.HasAnyRowOperation", null) != 0;
    }

    public ReadOnlyCollection<Operation> SelectGroupOperations(long groupId, long userEventId)
    {
        return Query("Operation.SelectGroupOperations", new { GroupId = groupId, UserEventId = userEventId });
    }
}
