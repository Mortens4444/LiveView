namespace Database.Enums
{
    public enum Setting
    {
        ShowOnSelectedDisplayWhenOpenedFromControlCenter,
        ShowOnFullscreenDisplayWhenOpenedFromControlCenter,
        ShowOnSelectedDisplayWhenOpenedFromSequence,
        ShowOnFullscreenDisplayWhenOpenedFromSequence,
        StartSequenceAsAnMdiParent,
        FormBackgroundColor,
        ListViewBackgroundColor,
        ListViewForeColor,
        TreeViewBackgroundColor,
        TreeViewForeColor,
        GroupBoxBackgroundColor,
        GroupBoxForeColor,
        PictureBoxBackgroundColor,
        PictureBoxForeColor,
        LinkColor,
        MenuBackgroundColor,
        MenuSelectedColor,
        MenuForegroundColor,
        StatusStripBackgroundColor,
        StatusStripForeColor,
        ComboBoxBackgroundColor,
        BoxForeColor,
        ComboBoxForeColor,
        NumericUpDownBackgroundColor,
        NumericUpDownForeColor,
        RichTextBoxBackgroundColor,
        RichTextBoxForeColor,
        TextBoxBackgroundColor,
        TextBoxForeColor,
        UseCustomControlColors,
        Language,
        LanguageFileHash,
        CameraMoveValue,
        FPS,
        RestartTemplate,
        MaximumTimeToWaitForNewPicture,
        MaximumDeflectionBetweenLiveViewAndRecorder,
        StatisticMessageAfterEveryMinutes,
        TimeBetweenCheckVideoServers,
        MaximumTimeToWaitForAVideoServerIs,
        ReduceSequenceUsageOfNetworkAndCPU,
        Deblock,
        CloseSequenceApplicationOnFullScreenDisplayDevice,
        LiveView,
        Threading,
        OpenMotionPopupWhenProgramStarts,
        UseCustomNoSignalImage,
        VerboseDebugLogging,
        AutoLoginUser,
        OpenControlCenterWhenProgramStarts,
        AutoLoadedTemplate,
        WatchdogPort,
        KBD300ACOMPort,
        VideoServerIdentifierDisplayName,
        VideoServerIdentifierIpAddress,
        VideoServerIdentifierNone,
        CameraFont,
        CameraLargeFontSize,
        CameraSmallFontSize,
        CameraFontColor,
        CameraFontShadowColor,
        CameraOpenedAfterLogin,
        /// <summary>The connection URL of the recorder service on another computer (https://liveview:key@host:port/?sha256=hash); empty: the recorder of this computer.</summary>
        RecorderUrl,
        /// <summary>The password of the camera image streams of the agents (see LiveView.Core CameraStreamPassword); made at random when first needed.</summary>
        CameraStreamPassword,
        /// <summary>LiveView starts the web server (LiveView.WebApi, the page for phones) too; off by default.</summary>
        StartWebServerWhenProgramStarts,
        /// <summary>LiveView starts the agent (LiveView.Agent) of its own computer too; off by default.</summary>
        StartAgentWhenProgramStarts,
        /// <summary>The password of the screen cameras of that agent, encrypted like the ones of the cameras; empty: the one in the configuration file of the agent.</summary>
        ScreenCamerasPassword,
        /// <summary>Every license plate that is read is stored in the SeenLicensePlates table, not only the wanted and the too fast ones; off by default.</summary>
        StoreSeenLicensePlates,
        /// <summary>The rows of the SeenLicensePlates table are deleted after this many days.</summary>
        SeenLicensePlateRetentionDays,
        /// <summary>The agent of this computer shares its microphone too, next to the sound of the computer; off by default.</summary>
        ShareMicrophoneOfThisComputer,
        /// <summary>The pictures of all cameras are on (1) or off (0) on the map of the main window; -1: as it was set in the map creator, until the button of the map is used.</summary>
        ShowEveryCameraPictureOnMap,
        /// <summary>The Home key moves the mouse pointer to the window of LiveView, in every program: the others do not get the key then; off by default.</summary>
        HomeKeySetsMousePosition,
        /// <summary>The cameras of the "3D picture" window, their angles of view and distances (see DepthCameraSettings of LiveView).</summary>
        DepthCameras,
        /// <summary>The camera whose picture a phone sees in a video call: its id, 0: none, empty: the webcam of this computer.</summary>
        PhoneCallCamera,
        /// <summary>The microphone that a phone hears in a video call: its id in Windows, empty: the default one.</summary>
        PhoneCallMicrophone,
        /// <summary>The agent of this computer sends its pictures as WebP instead of JPEG: less data, much more processor time; off by default.</summary>
        CompressPicturesOfThisComputer,
        /// <summary>So many of the wanted persons who look the most alike are shown by the Face match window when it searches the whole list.</summary>
        WantedPersonMatchCount,
        /// <summary>The Control Center was open when LiveView was used the last time: it is opened with the program only then.</summary>
        ControlCenterIsOpen,
        /// <summary>The heights of the parts of the Control Center that the user can change: sequences;displays;templates.</summary>
        ControlCenterSectionHeights,
        /// <summary>Dark windows; on by default. A personal option; the general option with the same name is the choice of the last user: nobody is logged in yet when LiveView starts.</summary>
        DarkMode,
    }
}
