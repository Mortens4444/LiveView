using LiveView.Agent.Maui.Services;

namespace LiveView.Agent.Maui.Interfaces
{
    /// <summary>
    /// Opens the cameras of the phone one after the other, and takes their pictures. Everything but <see cref="CaptureAsync"/> is called on the UI thread.
    /// </summary>
    public interface IPhoneCameraDevice
    {
        /// <summary>
        /// The camera is only open while somebody watches it. A preview on the screen is always open.
        /// </summary>
        bool ClosesUnwatched { get; }

        /// <summary>
        /// The camera was open, but the phone took it away, e.g. for another app.
        /// </summary>
        bool IsLost { get; }

        /// <summary>
        /// Closes the open camera and opens another one. Returns when its pictures are good to send.
        /// </summary>
        /// <returns>Null, or the reason why it cannot be opened.</returns>
        Task<string?> OpenAsync(PhoneCamera camera);

        /// <summary>
        /// Does nothing when no camera is open.
        /// </summary>
        Task CloseAsync();

        /// <param name="longerSide">The longer side of the picture in pixels.</param>
        /// <param name="compress">WebP instead of JPEG, where the phone can make it.</param>
        /// <returns>Null when there is no picture.</returns>
        Task<byte[]?> CaptureAsync(int longerSide, bool compress, CancellationToken token);
    }
}
