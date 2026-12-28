using Database.Services;
using LiveView.Recording;
using Microsoft.Extensions.Logging;
using Mtf.Network;
using System;

namespace LiveView.Core.Services.Sound
{
    /// <summary>The sound of this computer next to the picture of its screens.</summary>
    public static class ComputerSound
    {
        /// <summary>What the configuration file allows. The microphone is off until it is turned on: it records the people near the computer.</summary>
        public static SoundSources GetSources()
        {
            return (AppConfig.GetBoolean(Database.Constants.ScreenCamerasSound, true) ? SoundSources.Computer : SoundSources.None)
                | (AppConfig.GetBoolean(Database.Constants.ScreenCamerasMicrophone) ? SoundSources.Microphone : SoundSources.None);
        }

        /// <summary>Serves it as http://address:port/sound, which <see cref="ScreenSoundReader"/> and the players can read. Nothing without a source.</summary>
        public static void AddTo(MjpegServer server, SoundSources sources, ILogger logger)
        {
            if (server == null)
            {
                throw new ArgumentNullException(nameof(server));
            }

            if (sources != SoundSources.None)
            {
                server.AddContent(ScreenSoundReader.Path, ScreenSoundReader.ContentType, () => new ComputerSoundReader(sources, error => logger.LogWarning(error)));
            }
        }
    }
}
