using Camera.MAUI;
using LiveView.Agent.Maui.Services;
using Mtf.Network;
using Mtf.Network.EventArg;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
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

        private bool playing;
        private bool restartWhenResumed;
        private ImageCaptureServer? imageCaptureServer;
        private LiveViewConnector? liveViewConnector;
        private VoiceSender? voiceSender;
        private string cameraStreamPassword = String.Empty;
        private string? cameraName;
        private Window? window;
        private bool settingsShown = true;
        private bool logShown;

        /// <summary>
        /// Somebody tried to get the picture with another password: most likely LiveView, when the password was mistyped here.
        /// </summary>
        private bool passwordRefused;
        private readonly Queue<string> logLines = new();

        /// <summary>
        /// Read by the connector on a background thread; 0 while the capture server does not run.
        /// </summary>
        private volatile int cameraCaptureServerPort;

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
                    AgentSettings.SelectedCamera = value.Info.DeviceId;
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
            ShowStateOnButtons();
            cameraView.Loaded += (s, e) => LoadCameras();
            DeviceDisplay.KeepScreenOn = true;
            _ = LoadPasswordAsync();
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
            SelectedCamera = AvailableCameras.FirstOrDefault(camera => camera.Info.DeviceId == remembered) ?? AvailableCameras.FirstOrDefault();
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
        /// Android takes the camera away from an app in the background. Stop cleanly, so that LiveView sees the agent
        /// leave instead of a stream that silently stops, and start again when the app comes back.
        /// </summary>
        private async void Window_Stopped(object? sender, EventArgs e)
        {
            await RunExclusiveAsync(async () =>
            {
                if (playing)
                {
                    restartWhenResumed = true;
                    await StopAsync();
                }
            });
        }

        private async void Window_Resumed(object? sender, EventArgs e)
        {
            await RunExclusiveAsync(async () =>
            {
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
            _ = StopVoiceAsync("Off");
            StopStreaming();
        }

        private async Task RunExclusiveAsync(Func<Task> operation)
        {
            await operationLock.WaitAsync();
            startStopButton.IsEnabled = false;
            talkButton.IsEnabled = false;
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
                talkButton.IsEnabled = playing;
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

            cameraView.Camera = settings.Camera.Info;
            var result = await cameraView.StartCameraAsync(new Size(1280, 720));
            if (result != CameraResult.Success)
            {
                await DisplayAlertAsync("Error", $"The camera cannot be started: {result}", "OK");
                return;
            }

            playing = true;
            passwordRefused = false;
            startStopButton.Text = "Stop";
            try
            {
                StartStreaming(settings);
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
                await StopVoiceAsync("Off");
            }
            catch (Exception ex)
            {
                // The rest has to be stopped too.
                Console.Error.WriteLine($"The microphone cannot be stopped: {ex}");
            }

            // The network goes down even if the camera cannot be stopped.
            StopStreaming();
            playing = false;
            startStopButton.Text = "Start";
            serverLabel.Text = "Server: Not started";
            Log("The camera is stopped.");
            ShowStateOnButtons();

            var result = await cameraView.StopCameraAsync();
            if (result != CameraResult.Success)
            {
                await DisplayAlertAsync("Error", $"The camera cannot be stopped: {result}", "OK");
            }
        }

        private void StartStreaming(StartSettings settings)
        {
            // LiveView gets the picture only with the camera stream password of its General options.
            var server = new ImageCaptureServer(new CameraViewImageSource(cameraView), settings.CameraName)
            {
                BufferSize = settings.BufferSize,
                FPS = settings.Fps,
                Password = settings.Password
            };
            imageCaptureServer = server;

            // No address: the server listens on every interface. LiveView connects to the address the agent reached it
            // from, and that is only known once connected. The capture server owns (and disposes) the token source.
            var listener = server.StartVideoCaptureServer(new CancellationTokenSource());
            cameraName = settings.CameraName;
            cameraStreamPassword = settings.Password;
            cameraCaptureServerPort = ((IPEndPoint)listener.Socket.LocalEndPoint!).Port;
            serverLabel.Text = $"Server: listening on port {cameraCaptureServerPort}";
            Log($"The camera '{settings.Camera.Name}' is started, port {cameraCaptureServerPort}.");
            server.ErrorOccurred += CaptureServer_ErrorOccurred;
            listener.ErrorOccurred += CaptureServer_ErrorOccurred;

            var connector = new LiveViewConnector(settings.CameraName, () => cameraCaptureServerPort, StopVideoCaptureAsync);
            connector.StatusChanged += LiveViewConnector_StatusChanged;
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
                connector.Dispose();
            }

            StopCaptureServer();
            connectionLabel.Text = "LiveView: Not connected";
        }

        private void StopCaptureServer()
        {
            cameraCaptureServerPort = 0;
            var server = imageCaptureServer;
            imageCaptureServer = null;
            server?.Dispose();
        }

        /// <summary>
        /// LiveView asked to stop a video capture: stop the capture server of this camera, but stay connected, as the
        /// Windows agent does. Called on the connection's receiving thread.
        /// </summary>
        private Task StopVideoCaptureAsync(string videoCaptureId)
        {
            return MainThread.InvokeOnMainThreadAsync(() =>
            {
                if (imageCaptureServer != null && videoCaptureId == cameraName)
                {
                    StopCaptureServer();
                    serverLabel.Text = "Server: Stopped by LiveView";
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

        private void CaptureServer_ErrorOccurred(object? sender, ExceptionEventArgs e)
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
