using Database.Models;
using Mtf.Database.Interfaces;

namespace Database.Interfaces
{
    public interface IRecorderRepository : IRepository<Recorder, int>
    {
    }
}
