using System;

namespace LiveView.Agent.Services
{
    /// <summary>Something that has images only while it is open, e.g. a webcam.</summary>
    public interface ICaptureDevice : IDisposable
    {
        string Name { get; }

        /// <returns>False when it cannot be opened now, e.g. it is not connected or another program uses it.</returns>
        bool Open();

        /// <returns>The encoded image, null when there is none.</returns>
        byte[] Read();

        /// <summary>It can be opened again.</summary>
        void Close();
    }
}
