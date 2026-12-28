using Database.Enums;
using Database.Interfaces;
using Database.Models;

namespace Database.Repositories.InMemory;

public sealed class InMemorySpeedViolationRepository : InMemoryRepository<SpeedViolation, int>, ISpeedViolationRepository
{
    /// <summary>The pictures of a car that is not wanted were kept only for this.</summary>
    protected override void OnDeleted(SpeedViolation violation)
    {
        var plates = new InMemoryReadLicensePlateRepository();
        foreach (var id in new[] { violation.FirstReadLicensePlateId, violation.SecondReadLicensePlateId })
        {
            if (plates.Select(id)?.Status == LicensePlateStatus.NotWanted && !Items.Exists(other => other.FirstReadLicensePlateId == id || other.SecondReadLicensePlateId == id))
            {
                plates.Delete(id);
            }
        }
    }
}
