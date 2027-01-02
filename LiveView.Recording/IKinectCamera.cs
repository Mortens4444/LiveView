using System;
using System.IO;

namespace LiveView.Recording
{
    /// <summary>The colour camera of a Kinect on the computer of the recorder: it has no address on the network, its URL in the settings is <see cref="KinectCamera.Url"/>.</summary>
    public interface IKinectCamera : IDisposable
    {
        /// <exception cref="IOException">It cannot be used now, e.g. it is not connected or another program uses it.</exception>
        void Open();

        /// <summary>Waits for the next image.</summary>
        /// <returns>The JPEG image, null when there was none in this time.</returns>
        /// <exception cref="IOException">It does not work any more.</exception>
        byte[] Read(TimeSpan timeout);
    }

    public static class KinectCamera
    {
        /// <summary>The stream URL of the Kinect of the recorder. Only the recorder can open it, the camera windows watch it through the recorder.</summary>
        public const string Url = "kinect://color";

        public static bool IsKinect(string url)
        {
            return String.Equals(url?.Trim().TrimEnd('/'), Url, StringComparison.OrdinalIgnoreCase);
        }
    }
}
