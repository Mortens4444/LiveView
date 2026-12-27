using LibVLCSharp.Shared;
using System;
using System.IO;
using System.Threading.Tasks;

namespace CameraApp.Services
{
    /// <summary>
    /// Writes the cache of the VLC plugins (libvlc\win-x64\plugins\plugins.dat). Without it every start of VLC loads more than 300 plugins, which can take
    /// minutes when an antivirus checks them. The users may not write the installation folder, so the installer starts CameraApp.exe once with <see cref="Argument"/>.
    /// </summary>
    internal static class VlcPluginCache
    {
        public const string Argument = "--write-vlc-plugin-cache";

        private const int Success = 0;
        private const int Failure = 1;

        /// <summary>The installer waits for this process: it must end even when VLC hangs.</summary>
        private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(10);

        /// <summary>Returns the exit code of the process. Shows nothing, the installer ignores a failure: VLC works without the cache too, only slowly.</summary>
        public static int Write()
        {
            try
            {
                var libVlcFolder = Path.Combine(AppContext.BaseDirectory, "libvlc", "win-x64");
                var startTime = DateTime.UtcNow;
                var writing = Task.Run(() =>
                {
                    Core.Initialize(libVlcFolder);
                    using (new LibVLC("--reset-plugins-cache"))
                    {
                    }
                });

                // The time of a file may be less exact than the clock.
                return writing.Wait(Timeout)
                    && File.GetLastWriteTimeUtc(Path.Combine(libVlcFolder, "plugins", "plugins.dat")) >= startTime.AddSeconds(-2) ? Success : Failure;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                return Failure;
            }
        }
    }
}
