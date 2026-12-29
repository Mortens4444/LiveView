using Database.Interfaces;
using Database.Models;
using LiveView.Services.Network;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace LiveView.Services.Calls
{
    /// <summary>A camera whose picture the phone can see in a video call.</summary>
    public sealed record OwnCamera(int Id, string Name, bool IsWebcam)
    {
        public override string ToString()
        {
            return Name;
        }

        /// <param name="cameras">The ones that the user may view.</param>
        public static IReadOnlyList<OwnCamera> CreateList(IEnumerable<Camera> cameras, IVideoSourceRepository videoSourceRepository)
        {
            ArgumentNullException.ThrowIfNull(cameras);
            return cameras.OrderBy(camera => camera.CameraName).Select(camera => new OwnCamera(camera.Id, camera.CameraName, IsWebcamOfThisComputer(camera, videoSourceRepository))).ToList();
        }

        /// <param name="setting">The PhoneCallCamera setting: an id, 0 when no camera was chosen, empty until the user has chosen something.</param>
        /// <returns>Null when the phone gets no picture.</returns>
        public static OwnCamera Choose(IReadOnlyList<OwnCamera> cameras, string setting)
        {
            ArgumentNullException.ThrowIfNull(cameras);
            return Int32.TryParse(setting, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
                ? cameras.FirstOrDefault(camera => camera.Id == id)
                : cameras.FirstOrDefault(camera => camera.IsWebcam);
        }

        /// <summary>The agents call the webcams by their number.</summary>
        private static bool IsWebcamOfThisComputer(Camera camera, IVideoSourceRepository videoSourceRepository)
        {
            var videoSource = camera.VideoSourceId.HasValue ? videoSourceRepository.SelectVideoSourceInfo(camera.VideoSourceId) : null;
            return videoSource != null && Int32.TryParse(videoSource.Item2, NumberStyles.None, CultureInfo.InvariantCulture, out _) && LocalIpAddressChecker.IsLocal(videoSource.Item1);
        }
    }
}
