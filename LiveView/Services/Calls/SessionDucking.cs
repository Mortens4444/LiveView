using System;
using System.Runtime.InteropServices;

namespace LiveView.Services.Calls
{
    /// <summary>
    /// Windows turns the other sounds down while a microphone is used for communication. The voice of the other side is played by LiveView as an ordinary sound, so
    /// it would be turned down too.
    /// </summary>
    internal static class SessionDucking
    {
        private const int AllContexts = 0x17; // CLSCTX_ALL

        /// <summary>The sounds of LiveView keep their volume until it exits. Nothing happens when it cannot be set: then they are only quieter during a call.</summary>
        public static void TurnOff()
        {
            object enumerator = null;
            IMMDevice device = null;
            object manager = null;
            object session = null;
            try
            {
                enumerator = new MMDeviceEnumerator();
                ((IMMDeviceEnumerator)enumerator).GetDefaultAudioEndpoint(0, 0, out device);
                var managerId = typeof(IAudioSessionManager).GUID;
                device.Activate(ref managerId, AllContexts, IntPtr.Zero, out manager);
                ((IAudioSessionManager)manager).GetAudioSessionControl(IntPtr.Zero, 0, out session);
                ((IAudioSessionControl2)session).SetDuckingPreference(true);
            }
            catch (Exception ex) when (ex is COMException || ex is InvalidCastException || ex is UnauthorizedAccessException)
            {
                System.Diagnostics.Debug.WriteLine($"The ducking cannot be turned off: {ex.Message}");
            }
            finally
            {
                foreach (var comObject in new[] { session, manager, device, enumerator })
                {
                    if (comObject != null)
                    {
                        _ = Marshal.ReleaseComObject(comObject);
                    }
                }
            }
        }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumerator
        {
        }

        // Only the methods that are used have their parameters, the others keep the order of the table.
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            void EnumAudioEndpoints();
            void GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            void Activate(ref Guid interfaceId, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
        }

        [ComImport, Guid("BFA971F1-4D5E-40BB-935E-967039BFBEE4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionManager
        {
            void GetAudioSessionControl(IntPtr sessionId, uint flags, [MarshalAs(UnmanagedType.IUnknown)] out object session);
        }

        [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionControl2
        {
            void GetState();
            void GetDisplayName();
            void SetDisplayName();
            void GetIconPath();
            void SetIconPath();
            void GetGroupingParam();
            void SetGroupingParam();
            void RegisterAudioSessionNotification();
            void UnregisterAudioSessionNotification();
            void GetSessionIdentifier();
            void GetSessionInstanceIdentifier();
            void GetProcessId();
            void IsSystemSoundsSession();
            void SetDuckingPreference([MarshalAs(UnmanagedType.Bool)] bool optOut);
        }
    }
}
