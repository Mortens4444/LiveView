using Camera.MAUI;

namespace LiveView.Agent.Maui.Services
{
    /// <param name="Name">Different for every camera of the phone, unlike the name of <paramref name="Info"/>.</param>
    public sealed record PhoneCamera(CameraInfo Info, string Name);

    /// <summary>
    /// An item of the camera list in the settings: a camera of the phone, or all of them.
    /// </summary>
    /// <param name="Id">The app remembers the selected item by it.</param>
    public sealed record CameraChoice(string Id, string Name, IReadOnlyList<PhoneCamera> Cameras)
    {
        private const string AllCamerasId = "All";

        /// <summary>
        /// Many phones have several cameras on one side, or tell the same one twice, with a narrower picture. All of them are called "Front Camera"
        /// or "Back Camera", so those get a number, and in the list their horizontal angle of view too.
        /// </summary>
        public static IReadOnlyList<CameraChoice> CreateList(IEnumerable<CameraInfo> cameras)
        {
            var choices = cameras.GroupBy(camera => camera.Name).SelectMany(sameName => sameName.Count() == 1
                ? sameName.Select(camera => Create(new PhoneCamera(camera, camera.Name), String.Empty))
                : sameName.Select((camera, index) => Create(new PhoneCamera(camera, $"{camera.Name} {index + 1}"), GetAngle(camera)))).ToList();
            if (choices.Count > 1)
            {
                choices.Add(new CameraChoice(AllCamerasId, "All Cameras", choices.SelectMany(choice => choice.Cameras).ToList()));
            }

            return choices;
        }

        private static CameraChoice Create(PhoneCamera camera, string angle)
        {
            return new CameraChoice(camera.Info.DeviceId, camera.Name + angle, [camera]);
        }

        private static string GetAngle(CameraInfo camera)
        {
            // Camera.MAUI gives radians, and 0 when the phone does not tell the size of the sensor.
            return camera.HorizontalViewAngle > 0 ? $" ({camera.HorizontalViewAngle * 180 / Math.PI:0}°)" : String.Empty;
        }
    }
}
