using Mtf.Extensions.Interfaces;

namespace Database.Models;

public class InputOutputPortRule : IHaveId<int>, Mtf.Database.Interfaces.IHasIdentifier<int>
{
    public int Id { get; set; }

    public int DeviceId { get; set; }

    /// <summary>A rule belongs to an operation or to a user event.</summary>
    public int? OperationId { get; set; }

    public int? UserEventId { get; set; }

    public int PortNumber { get; set; }

    public bool ZeroSignalled { get; set; }
}
