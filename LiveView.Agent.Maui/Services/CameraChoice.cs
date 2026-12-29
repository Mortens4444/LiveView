using Camera.MAUI;

namespace LiveView.Agent.Maui.Services
{
    /// <summary>
    /// A camera of the phone in the list of the settings.
    /// </summary>
    /// <param name="Name">Different for every camera, unlike the name of <paramref name="Info"/>.</param>
    public sealed record CameraChoice(CameraInfo Info, string Name)
    {
        /// <summary>
        /// Many phones have several cameras on one side, or tell the same one twice, with a narrower picture. All of them are called "Front Camera"
        /// or "Back Camera", so those get a number and their horizontal angle of view.
        /// </summary>
        public static IEnumerable<CameraChoice> CreateList(IEnumerable<CameraInfo> cameras)
        {
            return cameras.GroupBy(camera => camera.Name).SelectMany(sameName => sameName.Count() == 1
                ? sameName.Select(camera => new CameraChoice(camera, camera.Name))
                : sameName.Select((camera, index) => new CameraChoice(camera, $"{camera.Name} {index + 1}{GetAngle(camera)}")));
        }

        private static string GetAngle(CameraInfo camera)
        {
            // Camera.MAUI gives radians, and 0 when the phone does not tell the size of the sensor.
            return camera.HorizontalViewAngle > 0 ? $" ({camera.HorizontalViewAngle * 180 / Math.PI:0}°)" : String.Empty;
        }
    }
}
