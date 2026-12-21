using Mtf.Controls.Video.Sunell.IPR67;
using System.Runtime.CompilerServices;

namespace CameraForms.Services
{
    /// <summary>
    /// Starts and stops the Sunell SDK of the process. The SDK and its wrapper are 32-bit: a method that calls the wrapper cannot even be compiled in a
    /// 64-bit process, so the calls are here, in methods compiled only when they are called (never inlined into the caller), only in 32-bit processes.
    /// </summary>
    public static class SunellSdk
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Init()
        {
            SunellVideoWindow.SdkInit();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Quit()
        {
            SunellVideoWindow.SdkQuit();
        }
    }
}
