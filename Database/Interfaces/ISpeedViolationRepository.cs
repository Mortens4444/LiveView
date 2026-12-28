using Database.Models;
using Mtf.Database.Interfaces;

namespace Database.Interfaces;

public interface ISpeedViolationRepository : IRepository<SpeedViolation, int>
{
}
