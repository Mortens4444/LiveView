using LiveView.Agent.Maui.Interfaces;
using LiveView.Agent.Maui.Services;
using Mtf.Network.EventArg;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Security.Authentication;

namespace LiveView.Agent.Maui
{
    public partial class MainPage : ContentPage
    {
        private const int DefaultBufferSize = 409600;
        private const int MinBufferSize = 4096;
        private const int MaxBufferSize = 16 * 1024 * 1024;
        private const int DefaultFps = 10;
        private const int MinFps = 1;
        private const int MaxFps = 30;
        private const int SlideMilliseconds = 250;
        private const int MaxLogLines = 200;

        private const string ServerAddressError = "IP address and port is needed in this format: 192.168.0.1:4444";

        /// <summary>
        /// LiveView splits its messages at these characters.
        /// </summary>
        private static readonly char[] ForbiddenCameraNameCharacters = { '|', ';', '=', '\r', '\n' };

        /// <summary>
        /// Start and stop (from the button or from the app lifecycle) run one at a time.
        /// </summary>
        private readonly SemaphoreSlim operationLock = new(1, 1);

        private readonly PreviewCamera previewCamera;

        /// <summary>
        /// Null until it is needed.
        /// </summary>
        private IPhoneCameraDevice? backgroundCamera;

        private bool playing;
        private bool startedWhenOpened;
        private bool restartWhenResumed;
        private CameraSwitcher? cameraSwitcher;
        private LiveViewConnector? liveViewConnector;
        private VoiceSender? voiceSender;
        private string cameraStreamPassword = String.Empty;
        private Window? window;
        private bool settingsShown = true;
        private bool logShown;

        /// <summary>
        /// Somebody tried to get the picture with another password: most likely LiveView, when the password was mistyped here.
        /// </summary>
        private bool passwordRefused;
        private readonly Queue<string> logLines = new();

        /// <summary>
        /// Read by the connector on a background thread.
        /// </summary>
        private volatile IReadOnlyList<CameraFeed> cameraFeeds = [];

        public ObservableCollection<CameraChoice> AvailableCameras { get; } = new();

        private CameraChoice? selectedCamera;

        public CameraChoice? SelectedCamera
        {
            get => selectedCamera;
            set
            {
                if (selectedCamera == value)
                {
                    return;
                }

                selectedCamera = value;
                OnPropertyChanged();
                if (value != null)
                {
                    AgentSettings.SelectedCamera = value.Id;
                }
            }
        }

        /// <summary>
        /// The key of the camera stream password in the secure storage of the phone (Android Keystore).
        /// </summary>
        private const string PasswordStorageKey = "CameraStreamPassword";

        public MainPage()
        {
            InitializeComponent();
            BindingContext = this;
            AgentSettings.Bind(serverEntry, "ServerAddress");
            AgentSettings.Bind(cameraNameEntry, "CameraName");
            AgentSettings.Bind(fpsEntry, "Fps");
            AgentSettings.Bind(bufferSizeEntry, "BufferSize");
            startWhenOpenedSwitch.IsToggled = AgentSettings.StartWhenOpened;
            sendInBackgroundSwitch.IsToggled = AgentSettings.SendInBackground;
            sendInBackgroundSwitch.IsVisible = sendInBackgroundLabel.IsVisible = BackgroundSending.IsSupported;
            compressPicturesSwitch.IsToggled = AgentSettings.CompressPictures;
            compressPicturesSwitch.IsVisible = compressPicturesLabel.IsVisible = PictureEncoder.IsWebPSupported;
            callButton.IsVisible = CallDevice.IsSupported;
            ShowStateOnButtons();
            SetScreen();
            cameraView.SizeChanged += (s, e) => PlaceCallPanel();
            previewCamera = new PreviewCamera(cameraView);
            var passwordLoaded = LoadPasswordAsync();
            cameraView.Loaded += async (s, e) =>
            {
                LoadCameras();
                await passwordLoaded;
                await StartWhenOpenedAsync();
            };
        }

        /// <summary>
        /// Only once: a camera that was stopped with the button stays stopped.
        /// </summary>
        private async Task StartWhenOpenedAsync()
        {
            if (AgentSettings.StartWhenOpened && !startedWhenOpened)
            {
                startedWhenOpened = true;
                await RunExclusiveAsync(() => playing ? Task.CompletedTask : StartAsync());
            }
        }

        /// <summary>
        /// When the app sends in the background too, the phone may turn its screen off, except during a call.
        /// </summary>
        private void SetScreen()
        {
            DeviceDisplay.KeepScreenOn = !AgentSettings.SendInBackground || call != null;
        }

        private void StartWhenOpenedSwitch_Toggled(object? sender, ToggledEventArgs e)
        {
            AgentSettings.StartWhenOpened = e.Value;
        }

        private void CompressPicturesSwitch_Toggled(object? sender, ToggledEventArgs e)
        {
            AgentSettings.CompressPictures = e.Value;
            foreach (var feed in cameraFeeds)
            {
                feed.SetCompression(e.Value);
            }
        }

        private async void SendInBackgroundSwitch_Toggled(object? sender, ToggledEventArgs e)
        {
            // It is also called when the page shows the remembered value.
            if (e.Value == AgentSettings.SendInBackground)
            {
                return;
            }

            AgentSettings.SendInBackground = e.Value;
            SetScreen();
            await RunExclusiveAsync(async () =>
            {
                if (AgentSettings.SendInBackground)
                {
                    await BackgroundSending.RequestNotificationAsync();
                }

                SetBackgroundSending();
            });
        }

        /// <summary>
        /// The service runs as long as the camera is started, because it cannot be started in the background any more. During a call it keeps the
        /// microphone too.
        /// </summary>
        private void SetBackgroundSending()
        {
            if (playing && AgentSettings.SendInBackground)
            {
                BackgroundSending.Start(call?.IsAnswered == true);
            }
            else
            {
                BackgroundSending.Stop();
            }
        }

        /// <summary>
        /// The password is long and typed on a phone: it is kept after the first successful start.
        /// </summary>
        private async Task LoadPasswordAsync()
        {
            try
            {
                var password = await SecureStorage.Default.GetAsync(PasswordStorageKey);
                if (!String.IsNullOrEmpty(password) && String.IsNullOrEmpty(passwordEntry.Text))
                {
                    passwordEntry.Text = password;
                }
            }
            catch (Exception ex)
            {
                // E.g. the keystore was reset: the password has to be typed in again.
                Console.WriteLine($"The camera stream password cannot be read from the secure storage: {ex.Message}");
            }
        }

        private static async Task SavePasswordAsync(string password)
        {
            try
            {
                await SecureStorage.Default.SetAsync(PasswordStorageKey, password);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"The camera stream password cannot be saved in the secure storage: {ex.Message}");
            }
        }

        protected override void OnAppearing()
        {
            base.OnAppearing();
            if (window == null && Window != null)
            {
                window = Window;
                window.Stopped += Window_Stopped;
                window.Resumed += Window_Resumed;
                window.Destroying += Window_Destroying;
            }
        }

        private void LoadCameras()
        {
            AvailableCameras.Clear();
            foreach (var camera in CameraChoice.CreateList(cameraView.Cameras))
            {
                AvailableCameras.Add(camera);
            }

            var remembered = AgentSettings.SelectedCamera;
            SelectedCamera = AvailableCameras.FirstOrDefault(camera => camera.Id == remembered) ?? AvailableCameras.FirstOrDefault();
        }

        private async void StartStopButton_Clicked(object? sender, EventArgs e)
        {
            await RunExclusiveAsync(() => playing ? StopAsync() : StartAsync());
        }

        private async void TalkButton_Clicked(object? sender, EventArgs e)
        {
            string? error = null;
            await RunExclusiveAsync(async () =>
            {
                if (voiceSender == null)
                {
                    error = await StartVoiceAsync();
                }
                else
                {
                    await StopVoiceAsync("Off");
                }
            });

            // After the operation: the camera could not be stopped in the background while the message is open.
            if (error != null)
            {
                await DisplayAlertAsync("Error", error, "OK");
            }
        }

        private async void CamerasToolbarItem_Clicked(object? sender, EventArgs e)
        {
            if (TryReadServerAddress(out var host, out _))
            {
                await ShowOverCameraAsync(new CamerasPage(host));
            }
            else
            {
                await DisplayAlertAsync("Error", ServerAddressError, "OK");
            }
        }

        private async void HelpToolbarItem_Clicked(object? sender, EventArgs e)
        {
            await ShowOverCameraAsync(new HelpPage());
        }

        private async void AboutToolbarItem_Clicked(object? sender, EventArgs e)
        {
            await ShowOverCameraAsync(new AboutPage());
        }

        /// <summary>
        /// Not PushAsync: that would take the camera view off the window, and LiveView would get no picture any more. A modal page leaves it there.
        /// </summary>
        private async Task ShowOverCameraAsync(ContentPage page)
        {
            // Two quick taps open one page.
            if (Navigation.ModalStack.Count == 0)
            {
                page.ToolbarItems.Add(new ToolbarItem { Text = "Close", Command = new Command(async () => await Navigation.PopModalAsync()) });
                await Navigation.PushModalAsync(new NavigationPage(page));
            }
        }

        private void ShowPasswordButton_Clicked(object? sender, EventArgs e)
        {
            passwordEntry.IsPassword = !passwordEntry.IsPassword;
            showPasswordButton.Text = passwordEntry.IsPassword ? "Show" : "Hide";
        }

        private async void SettingsButton_Clicked(object? sender, EventArgs e)
        {
            await ShowSettingsAsync(!settingsShown);
        }

        private async void LogButton_Clicked(object? sender, EventArgs e)
        {
            logShown = !logShown;
            ShowStateOnButtons();
            await SlideAsync(logPanel, logShown, Height);
        }

        private Task ShowSettingsAsync(bool show)
        {
            settingsShown = show;
            ShowStateOnButtons();
            return SlideAsync(settingsPanel, show, -Height);
        }

        /// <param name="distance">From the place of the panel to where it cannot be seen: negative above, positive below.</param>
        private static async Task SlideAsync(View panel, bool show, double distance)
        {
            panel.CancelAnimations();
            if (show && !panel.IsVisible)
            {
                panel.TranslationY = distance;
                panel.IsVisible = true;
            }

            var canceled = await panel.TranslateToAsync(0, show ? 0 : distance, SlideMilliseconds, show ? Easing.CubicOut : Easing.CubicIn);
            if (!canceled && !show)
            {
                panel.IsVisible = false;
            }
        }

        /// <summary>
        /// The button of a panel that is shown is yellow. The log is hidden most of the time: its button tells when there is something to read in it.
        /// </summary>
        private void ShowStateOnButtons()
        {
            SetPanelButton(settingsButton, settingsShown);
            SetPanelButton(logButton, logShown);
            logButton.Text = playing && (passwordRefused || liveViewConnector?.IsConnected != true) ? "Log ⚠" : "Log";
        }

        private static void SetPanelButton(Button button, bool isPanelShown)
        {
            button.BackgroundColor = GetColor(isPanelShown ? "PrimaryDark" : "Gray600");
            button.TextColor = GetColor(isPanelShown ? "PrimaryDarkText" : "White");
        }

        private static Color GetColor(string key)
        {
            return Application.Current != null && Application.Current.Resources.TryGetValue(key, out var color) ? (Color)color : Colors.Gray;
        }

        /// <summary>
        /// Can be called on any thread.
        /// </summary>
        private void Log(string text)
        {
            var line = $"{DateTime.Now:HH:mm:ss} {text}";
            MainThread.BeginInvokeOnMainThread(() =>
            {
                logLines.Enqueue(line);
                while (logLines.Count > MaxLogLines)
                {
                    logLines.Dequeue();
                }

                // The newest is the first.
                logLabel.Text = String.Join(Environment.NewLine, logLines.Reverse());
            });
        }

        /// <summary>
        /// The preview does not work in the background. Without the service that sends there, Android takes the camera away too: stop cleanly,
        /// so that LiveView sees the agent leave instead of a stream that silently stops, and start again when the app comes back.
        /// </summary>
        private async void Window_Stopped(object? sender, EventArgs e)
        {
            isInBackground = true;
            await RunExclusiveAsync(async () =>
            {
                if (playing && BackgroundSending.IsRunning)
                {
                    await StopVoiceAsync("Off");
                    cameraSwitcher?.Use(backgroundCamera ??= BackgroundSending.CreateCamera());
                    Log("The app is in the background, it keeps sending.");
                }
                else if (playing)
                {
                    restartWhenResumed = true;
                    await StopAsync();
                }
            });
        }

        private async void Window_Resumed(object? sender, EventArgs e)
        {
            isInBackground = false;
            await RunExclusiveAsync(async () =>
            {
                cameraSwitcher?.Use(previewCamera);
                if (restartWhenResumed && !playing)
                {
                    restartWhenResumed = false;
                    await StartAsync();
                }
            });
        }

        private void Window_Destroying(object? sender, EventArgs e)
        {
            restartWhenResumed = false;
            _ = EndCallAsync("The app of the phone was closed.");
            _ = StopVoiceAsync("Off");
            StopStreaming();
        }

        private async Task RunExclusiveAsync(Func<Task> operation)
        {
            await operationLock.WaitAsync();
            startStopButton.IsEnabled = false;
            talkButton.IsEnabled = false;
            callButton.IsEnabled = false;
            try
            {
                await operation();
            }
            catch (Exception ex)
            {
                await DisplayAlertAsync("Error", ex.Message, "OK");
            }
            finally
            {
                startStopButton.IsEnabled = true;
                SetCallButtons();
                operationLock.Release();
            }
        }

        private async Task StartAsync()
        {
            // Everything is checked before the camera starts, so that a bad setting leaves nothing running.
            if (!TryReadSettings(out var settings, out var error))
            {
                await DisplayAlertAsync("Error", error, "OK");
                return;
            }

            if (await previewCamera.StartAsync(settings.Camera.Cameras[0]) is string reason)
            {
                await DisplayAlertAsync("Error", $"The camera cannot be started: {reason}", "OK");
                return;
            }

            playing = true;
            passwordRefused = false;
            startStopButton.Text = "Stop";
            try
            {
                StartStreaming(settings);
                SetBackgroundSending();
            }
            catch
            {
                await StopAsync();
                throw;
            }

            await SavePasswordAsync(settings.Password);
            await passwordEntry.HideSoftInputAsync(CancellationToken.None);
            await ShowSettingsAsync(false);
        }

        /// <summary>
        /// The microphone is on until the button is tapped again, the app goes to the background or the connection is lost.
        /// </summary>
        /// <returns>The error, or null.</returns>
        private async Task<string?> StartVoiceAsync()
        {
            if (liveViewConnector == null)
            {
                return null;
            }

            if (await Permissions.RequestAsync<Permissions.Microphone>() != PermissionStatus.Granted)
            {
                return "The app is not allowed to use the microphone.";
            }

            var sender = new VoiceSender(liveViewConnector, cameraStreamPassword);
            sender.Failed += VoiceSender_Failed;
            voiceSender = sender;
            voiceLabel.Text = "Microphone: Starting...";
            try
            {
                await sender.StartAsync();
            }
            catch (Exception) when (!ReferenceEquals(sender, voiceSender))
            {
                // The window was closed meanwhile.
                return null;
            }
            catch (Exception ex)
            {
                await StopVoiceAsync("Off");
                return $"LiveView cannot play your voice. {ex.Message}";
            }

            talkButton.Text = "Stop talking";
            voiceLabel.Text = "Microphone: On, LiveView plays your voice";
            return null;
        }

        private async Task StopVoiceAsync(string status)
        {
            var sender = voiceSender;
            if (sender == null)
            {
                return;
            }

            voiceSender = null;
            sender.Failed -= VoiceSender_Failed;
            talkButton.Text = "Talk";
            voiceLabel.Text = $"Microphone: {status}";
            await sender.StopAsync();
        }

        private void VoiceSender_Failed(object? sender, string reason)
        {
            MainThread.BeginInvokeOnMainThread(async () => await RunExclusiveAsync(async () =>
            {
                if (sender != null && ReferenceEquals(sender, voiceSender))
                {
                    await StopVoiceAsync($"Off. {reason}");
                }
            }));
        }

        private async Task StopAsync()
        {
            try
            {
                await EndCallAsync("The camera of the phone was stopped.");
                await StopVoiceAsync("Off");
            }
            catch (Exception ex)
            {
                // The rest has to be stopped too.
                Console.Error.WriteLine($"The call or the microphone cannot be stopped: {ex}");
            }

            // The network goes down even if the camera cannot be stopped.
            var switcher = cameraSwitcher;
            StopStreaming();
            playing = false;
            startStopButton.Text = "Start";
            serverLabel.Text = "Server: Not started";
            Log("The camera is stopped.");
            ShowStateOnButtons();

            await (switcher == null ? previewCamera.CloseAsync() : switcher.StopAsync());
        }

        private void StartStreaming(StartSettings settings)
        {
            cameraStreamPassword = settings.Password;

            // The first camera has the plain name: LiveView finds it whether one or all cameras are selected.
            cameraFeeds = settings.Camera.Cameras.Select((camera, index) => new CameraFeed(index == 0 ? settings.CameraName : $"{settings.CameraName} - {camera.Name}",
                camera, settings.BufferSize, settings.Fps, AgentSettings.CompressPictures, settings.Password)).ToList();
            foreach (var feed in cameraFeeds)
            {
                feed.ErrorOccurred += CameraFeed_ErrorOccurred;
                feed.Start();
                Log($"The camera '{feed.Camera.Name}' is started as '{feed.Name}', port {feed.Port}.");
            }

            ShowPorts();
            cameraSwitcher = new CameraSwitcher(previewCamera, cameraFeeds, Log);
            cameraSwitcher.Start();

            var connector = new LiveViewConnector(() => cameraFeeds.Where(feed => feed.IsRunning), StopVideoCaptureAsync);
            connector.StatusChanged += LiveViewConnector_StatusChanged;
            connector.CallMessageArrived += LiveViewConnector_CallMessageArrived;
            connector.Disconnected += LiveViewConnector_Disconnected;
            liveViewConnector = connector;
            connector.Start(settings.ServerHost, settings.ServerPort);
        }

        private void StopStreaming()
        {
            var connector = liveViewConnector;
            liveViewConnector = null;
            if (connector != null)
            {
                connector.StatusChanged -= LiveViewConnector_StatusChanged;
                connector.CallMessageArrived -= LiveViewConnector_CallMessageArrived;
                connector.Disconnected -= LiveViewConnector_Disconnected;
                connector.Dispose();
            }

            _ = cameraSwitcher?.StopAsync();
            cameraSwitcher = null;
            BackgroundSending.Stop();
            foreach (var feed in cameraFeeds)
            {
                feed.Dispose();
            }

            cameraFeeds = [];
            connectionLabel.Text = "LiveView: Not connected";
        }

        private void ShowPorts()
        {
            var ports = cameraFeeds.Where(feed => feed.IsRunning).Select(feed => feed.Port).ToList();
            serverLabel.Text = ports.Count == 0 ? "Server: Stopped by LiveView" : $"Server: listening on port {String.Join(", ", ports)}";
        }

        /// <summary>
        /// LiveView asked to stop a video capture: stop the capture server of this camera, but stay connected, as the
        /// Windows agent does. Called on the connection's receiving thread.
        /// </summary>
        private Task StopVideoCaptureAsync(string videoCaptureId)
        {
            return MainThread.InvokeOnMainThreadAsync(() =>
            {
                if (cameraFeeds.FirstOrDefault(feed => feed.IsRunning && feed.Name == videoCaptureId) is CameraFeed feed)
                {
                    feed.Dispose();
                    ShowPorts();
                }
            });
        }

        private void LiveViewConnector_StatusChanged(object? sender, string status)
        {
            Log(status);
            MainThread.BeginInvokeOnMainThread(() =>
            {
                if (sender != null && ReferenceEquals(sender, liveViewConnector))
                {
                    connectionLabel.Text = $"LiveView: {status}";
                    ShowStateOnButtons();
                }
            });
        }

        private void CameraFeed_ErrorOccurred(object? sender, ExceptionEventArgs e)
        {
            if (e.Exception is not AuthenticationException)
            {
                Log(e.Exception.Message);
                return;
            }

            Log($"{e.Exception.Message} Copy the password from LiveView: General options, Camera streams tab.");
            MainThread.BeginInvokeOnMainThread(() =>
            {
                passwordRefused = true;
                ShowStateOnButtons();
            });
        }

        private bool TryReadSettings([NotNullWhen(true)] out StartSettings? settings, out string error)
        {
            settings = null;

            if (!TryReadServerAddress(out var serverHost, out var serverPort))
            {
                error = ServerAddressError;
                return false;
            }

            var password = passwordEntry.Text?.Trim() ?? String.Empty;
            if (password.Length == 0)
            {
                error = "The camera stream password is needed: LiveView shows it in General options, on the Camera streams tab.";
                return false;
            }

            var name = cameraNameEntry.Text?.Trim() ?? String.Empty;
            if (name.Length == 0 || name.IndexOfAny(ForbiddenCameraNameCharacters) >= 0)
            {
                error = "The camera name cannot be empty and cannot contain the characters | ; =";
                return false;
            }

            if (SelectedCamera == null)
            {
                error = "Select a camera.";
                return false;
            }

            var bufferSize = ReadClampedNumber(bufferSizeEntry, MinBufferSize, MaxBufferSize, DefaultBufferSize);
            var fps = ReadClampedNumber(fpsEntry, MinFps, MaxFps, DefaultFps);

            settings = new StartSettings(serverHost, serverPort, password, name, SelectedCamera, bufferSize, fps);
            error = String.Empty;
            return true;
        }

        private bool TryReadServerAddress(out string host, out ushort port)
        {
            var address = serverEntry.Text?.Trim() ?? String.Empty;
            var separatorIndex = address.LastIndexOf(':');
            host = separatorIndex > 0 ? address[..separatorIndex] : String.Empty;
            port = 0;
            return separatorIndex > 0 && UInt16.TryParse(address[(separatorIndex + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out port) && port != 0;
        }

        /// <summary>
        /// Puts the number of <paramref name="entry"/> into the range (the default when it is not a number) and shows the value used.
        /// </summary>
        private static int ReadClampedNumber(Entry entry, int min, int max, int defaultValue)
        {
            var value = Int32.TryParse(entry.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
                ? Math.Clamp(number, min, max)
                : defaultValue;
            entry.Text = value.ToString(CultureInfo.InvariantCulture);
            return value;
        }

        private sealed record StartSettings(string ServerHost, ushort ServerPort, string Password, string CameraName, CameraChoice Camera, int BufferSize, int Fps);
    }
}
