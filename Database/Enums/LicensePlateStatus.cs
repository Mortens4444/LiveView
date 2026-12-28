namespace Database.Enums;

public enum LicensePlateStatus : byte
{
    NotWanted = 0,

    /// <summary>It is on the downloaded list of the wanted plates, but the police.hu page could not be asked whether it is still wanted.</summary>
    MayBeWanted = 1,

    Wanted = 2
}
