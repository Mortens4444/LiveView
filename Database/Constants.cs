namespace Database
{
    public static class Constants
    {
        public const string CameraAppExe = "CameraApp.exe";

        public const string SequenceExe = "Sequence.exe";

        // Configuration values

        public const string TopMost = "TopMost";
        public const string StartCameras = "StartCameras";
        public const string LiveViewServerIpAddress = "LiveView.Server.IpAddress";
        public const string LiveViewServerListenerPort = "LiveView.Server.ListenerPort";
        public const string LiveViewAgentImageCaptureServerFps= "LiveView.Agent.ImageCaptureServer.FPS";
        public const string LiveViewAgentHideConsoleWindow = "LiveView.Agent.HideConsoleWindow";

        /// <summary>The camera stream password for an agent that cannot read it from the database of LiveView; empty: from the database.</summary>
        public const string LiveViewAgentCameraStreamPassword = "LiveView.Agent.CameraStreamPassword";

        /// <summary>The password of the screens of the computer as IP cameras; empty: the screens are not shared.</summary>
        public const string ScreenCamerasPassword = "ScreenCameras.Password";

        /// <summary>127.0.0.1: only the programs of this computer can watch the screens; 0.0.0.0: every computer that reaches this one.</summary>
        public const string ScreenCamerasIpAddress = "ScreenCameras.IpAddress";
        public const string ScreenCamerasPort = "ScreenCameras.Port";
        public const string ScreenCamerasFps = "ScreenCameras.FPS";

        /// <summary>A wider picture is made smaller; 0: every picture keeps its size.</summary>
        public const string ScreenCamerasMaxWidth = "ScreenCameras.MaxWidth";

        /// <summary>The programs whose windows are IP cameras too, e.g. "notepad;chrome"; "*": every program; empty: none.</summary>
        public const string ScreenCamerasPrograms = "ScreenCameras.Programs";

        /// <summary>The screens and programs that are webcams of Windows too, e.g. "1;all;program/notepad"; empty: none.</summary>
        public const string ScreenCamerasWebcams = "ScreenCameras.Webcams";

        /// <summary>What this computer plays is shared next to the screens and the VNC server; true by default.</summary>
        public const string ScreenCamerasSound = "ScreenCameras.Sound";

        /// <summary>The default microphone of this computer is mixed into that sound; false by default.</summary>
        public const string ScreenCamerasMicrophone = "ScreenCameras.Microphone";

        /// <summary>The video files of <see cref="StartCameras"/> are IP cameras too, on this port. They have the address and the password of the screen cameras.</summary>
        public const string VideoCamerasPort = "VideoCameras.Port";
        public const string ShowDebugInfo = "ShowDebugInfo";

        /// <summary>The log is written to a file per day too (always in in-memory mode, where the log repository is lost at exit).</summary>
        public const string LogToFile = "Log.ToFile";

        public const string CameraPasswordCryptorKey = "CameraPasswordCryptorKey";
        public const string CameraPasswordCryptorIV = "CameraPasswordCryptorIV";
        public const string DatabaseServerPasswordCryptorKey = "DatabaseServerPasswordCryptorKey";
        public const string DatabaseServerPasswordCryptorIV = "DatabaseServerPasswordCryptorIV";
        public const string UserPasswordCryptorKey = "UserPasswordCryptorKey";
        public const string UserPasswordCryptorIV = "UserPasswordCryptorIV";
        public const string VideoServerPasswordCryptorKey = "VideoServerPasswordCryptorKey";
        public const string VideoServerPasswordCryptorIV = "VideoServerPasswordCryptorIV";
        public const string WindowsPasswordCryptorKey = "WindowsPasswordCryptorKey";
        public const string WindowsPasswordCryptorIV = "WindowsPasswordCryptorIV";

        public const string AttachDebugger = "AttachDebugger";
        public const string WaitAtStartup = "WaitAtStartup";

        public const string SunellCameraWindowRotateSpeed = "SunellCameraWindowRotateSpeed";
        public const string SunellLegacyCameraWindowRotateSpeed = "SunellLegacyCameraWindowRotateSpeed";
        public const string UseMiniSizeForFullscreenWindows = "UseMiniSizeForFullscreenWindows";
        public const string MiniFullscreenWindowWidth = "MiniFullscreenWindowWidth";
        public const string MiniFullscreenWindowHeight = "MiniFullscreenWindowHeight";
        public const string PipeServerName = "KBD300A_Pipe";

        public const string VideoCaptureClientBufferSize = "VideoCaptureClient.BufferSize";
        public const string MortoGraphyReadTimeoutInSeconds = "MortoGraphy.ReadTimeoutInSeconds";
        public const string MortoGraphyNoSignalTimeoutInSeconds = "MortoGraphy.NoSignalTimeoutInSeconds";
        public const string ImageCaptureServerBufferSize = "ImageCaptureServer.BufferSize";

        /// <summary>The agent sends the pictures of its video sources and of its desktop (VNC) as WebP instead of JPEG: less data, much more processor time; false by default.</summary>
        public const string ImageCaptureServerCompress = "ImageCaptureServer.Compress";

        public const string VideoSourceCameraWindowReconnectTimeout = "VideoSourceCameraWindowReconnectTimeout";

        public static string StartAppsWithRedirectedOutput = "StartAppsWithRedirectedOutput";
        public static string ProtectPasswordLength = "ProtectPasswordLength";
    }
}
