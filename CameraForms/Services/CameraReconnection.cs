using System;

namespace CameraForms.Services
{
    public static class CameraReconnection
    {
        /// <summary>Wait time before a camera window opens a lost stream (or one that cannot be opened) again.</summary>
        public static readonly TimeSpan Delay = TimeSpan.FromSeconds(3);
    }
}
