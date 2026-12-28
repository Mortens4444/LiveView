using System;

namespace LiveView.Core.Services.Sound
{
    /// <summary>What an agent shares next to the picture of the screens.</summary>
    [Flags]
    public enum SoundSources
    {
        None = 0,

        /// <summary>What the computer plays.</summary>
        Computer = 1,

        /// <summary>The default microphone: the people near the computer are heard too.</summary>
        Microphone = 2
    }
}
