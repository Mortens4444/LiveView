using Mtf.Police.Database.Models;
using Mtf.Police.Services;
using System;
using System.Threading.Tasks;

namespace LiveView.Services
{
    /// <summary>The list of the wanted persons, see <see cref="PoliceLists"/>.</summary>
    public class WantedPersonSource
    {
        public virtual bool IsAvailable => PoliceLists.Current != null;

        public virtual Task<WantedList<WantedPerson>> ReadAsync()
        {
            return PoliceLists.Current.ReadPersonsAsync();
        }

        /// <summary>Downloads the list from police.hu (about 6 minutes).</summary>
        public virtual Task UpdateAsync(IProgress<WantedListProgress> progress)
        {
            return PoliceLists.Current.UpdatePersonsAsync(new KoralPersonService(), progress);
        }
    }
}
