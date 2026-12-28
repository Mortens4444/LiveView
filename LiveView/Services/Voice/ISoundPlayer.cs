using System;

namespace LiveView.Services.Voice
{
    /// <summary>Plays a sound that arrives in pieces.</summary>
    public interface ISoundPlayer : IDisposable
    {
        /// <summary>Puts a piece (16-bit little-endian samples, mono) after the ones that are still played. It does not wait.</summary>
        void Play(byte[] samples);

        /// <summary>Nothing more comes: the pieces it has are played, then the player is closed.</summary>
        void Finish();
    }
}
