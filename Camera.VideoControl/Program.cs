using System;

namespace CameraApp.VideoControl
{
    internal static class Program
    {
        /// <summary>Shows one camera, exactly like CameraApp, but in a 32-bit process.</summary>
        [STAThread]
        private static void Main(string[] args)
        {
            global::CameraApp.Program.Run(args);
        }
    }
}
