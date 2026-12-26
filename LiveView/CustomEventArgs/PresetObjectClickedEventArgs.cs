using Database.Enums;
using Database.Models;

namespace LiveView.CustomEventArgs
{
    public class PresetObjectClickedEventArgs
    {
        public Camera Camera { get; private set; }

        /// <summary>The custom command that moves the camera to the preset, e.g. PTZ_Load_Preset_3.</summary>
        public CameraFunctionType? FunctionType { get; private set; }

        public PresetObjectClickedEventArgs(Camera camera, CameraFunctionType? functionType)
        {
            Camera = camera;
            FunctionType = functionType;
        }
    }
}
