using Database.Interfaces;
using Database.Models;

namespace Database.Repositories.InMemory;

public sealed class InMemoryRoadSectionRepository : InMemoryRepository<RoadSection, int>, IRoadSectionRepository
{
}
