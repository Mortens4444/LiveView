using Database.Interfaces;
using Database.Models;
using System.Linq;

namespace Database.Repositories.InMemory;

public sealed class InMemoryReadLicensePlateRepository : InMemoryRepository<ReadLicensePlate, int>, IReadLicensePlateRepository
{
    protected override void OnDeleted(ReadLicensePlate plate)
    {
        foreach (var violation in InMemoryStore<SpeedViolation>.Items.Where(violation => violation.FirstReadLicensePlateId == plate.Id || violation.SecondReadLicensePlateId == plate.Id).ToList())
        {
            new InMemorySpeedViolationRepository().Delete(violation.Id);
        }
    }
}
