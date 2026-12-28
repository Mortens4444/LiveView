using System;

namespace Database.Models;

/// <summary>A person of the public list of police.hu (wanted by an arrest warrant), as Kalmar keeps it.</summary>
public class WantedPerson
{
    /// <summary>The number of the page of the person on police.hu.</summary>
    public string KoralRecordId { get; set; }

    public string Name { get; set; }

    public string CrimeDescription { get; set; }

    public string ImageUrl { get; set; }

    /// <summary>UTC. Kalmar does not delete the persons that police.hu has removed: they are the ones with an older time than the others.</summary>
    public DateTime LastSeenAt { get; set; }
}
