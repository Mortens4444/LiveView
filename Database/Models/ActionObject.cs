using Database.Enums;
using Mtf.Extensions.Interfaces;

namespace Database.Models;

public class ActionObject : IHaveId<int>, Mtf.Database.Interfaces.IHasIdentifier<int>
{
    public int Id { get; set; }

    public MapActionType ActionType { get; set; }

    public int ActionReferencedId { get; set; }

    /// <summary>GoToPreset: the custom command (e.g. PTZ_Load_Preset_3) to send to the camera of ActionReferencedId, otherwise null.</summary>
    public CameraFunctionType? FunctionId { get; set; }

    public string Comment { get; set; }

    public int X { get; set; }

    public int Y { get; set; }

    public int Width { get; set; }

    public int Height { get; set; }

    public byte[] Image { get; set; }
}
