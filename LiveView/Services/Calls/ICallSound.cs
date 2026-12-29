using System;

namespace LiveView.Services.Calls
{
    /// <summary>The microphone and the loudspeaker of this computer during a call. Disposing it turns both off.</summary>
    public interface ICallSound : IDisposable
    {
        /// <summary>Puts a piece (16-bit little-endian samples, mono) after the ones that are still played. It does not wait.</summary>
        void Play(byte[] samples);
    }
}
