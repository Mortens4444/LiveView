using CameraForms.Dto;
using CameraForms.Extensions;
using CameraForms.Interfaces;
using CameraForms.Services;
using Database.Enums;
using Database.Interfaces;
using Database.Models;
using Database.Services;
using LiveView.Core.Dependencies;
using LiveView.Core.Dto;
using LiveView.Core.Extensions;
using LiveView.Core.Services;
using LiveView.Core.Services.Net;
using LiveView.Core.Services.Pipe;
using Microsoft.Extensions.DependencyInjection;
using Mtf.Controls.Interfaces;
using Mtf.LanguageService;
using Mtf.MessageBoxes;
using Mtf.Network.EventArg;
using Mtf.Permissions.Enums;
using Mtf.Permissions.Services;
using Mtf.Windows.Forms.Extensions;
using System;
using System.ComponentModel;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Timer = System.Timers.Timer;

namespace CameraForms.Forms
{
    public partial class VideoSourceCameraWindow : Form, IVideoWindow
    {
        private static readonly Pen red = new Pen(new SolidBrush(Color.Red), 3);
        private readonly DisplayDto display;
        private readonly PermissionManager<User> permissionManager;
        private readonly ICameraFunctionRepository cameraFunctionRepository;
        private readonly IPersonalOptionsRepository personalOptionsRepository;
        //private readonly IAgentRepository agentRepository;
        private readonly IVideoSourceRepository videoSourceRepository;
        private readonly PermissionSetter permissionSetter;

        private readonly KBD300ASimulatorServer kBD300ASimulatorServer;

        /// <summary>"No signal" is shown when no new frame arrived for this long (milliseconds).</summary>
        private readonly int frameTimeout = 1500;

        /// <summary>How often the arrival of the frames is checked (milliseconds).</summary>
        private const int FrameCheckInterval = 250;

        private readonly Rectangle rectangle;
        private readonly CancellationTokenSource cancellationTokenSource = new CancellationTokenSource();

        /// <summary>Taken once: it can be checked after the token source is disposed, too.</summary>
        private readonly CancellationToken cancellationToken;
        private readonly VideoCaptureSourceCameraInfo videoCaptureSourceCameraInfo;
        private readonly Camera camera;
        private readonly GridCamera gridCamera;
        private readonly int reconnectTimeout;
        private readonly ICameraRegister cameraRegister;

        private Timer frameTimer;
        private MyVideoCaptureClient videoCaptureClient;

        /// <summary>The newest frame that the UI thread has not shown yet; a newer frame replaces (and disposes) it.</summary>
        private Image pendingFrame;

        /// <summary>1 while a call of <see cref="ShowPendingFrame"/> waits on the UI thread.</summary>
        private int frameShowPosted;

        /// <summary><see cref="Environment.TickCount64"/> of the last new frame and of the last frame of any kind (unchanged ones too).</summary>
        private long lastNewFrameTicks;
        private long lastAnyFrameTicks;

        private int signalLost;
        private int reconnecting;
        //private PermissionMonitor permissionMonitor;
        private FullScreenCameraMessageHandler fullScreenCameraMessageHandler;

        private bool frameUnchanged;
        //private int largeFontSize;
        //private string fontFamily;
        //private Color fontColor;
        //private SolidBrush fontBrush;
        private Point location = new Point(10, 10);
        private readonly string cameraName;

        [Browsable(true)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
        [Description("Text to be displayed on the control.")]
        public string OverlayText
        {
            get
            {
                return Text;
            }
            set
            {
                Text = value;
            }
        }

        [Browsable(true)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
        [Description("Font type of the text to be displayed on the control.")]
        public Font OverlayFont { get; set; } = new Font("Arial", 32f, FontStyle.Bold);

        [Browsable(true)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
        [Description("Color of the text to be displayed on the control.")]
        public Brush OverlayBrush { get; set; } = Brushes.White;

        [Browsable(true)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
        [Description("Background color of the text to be displayed on the control.")]
        public Color OverlayBackgroundColor { get; set; } = Color.White;

        [Browsable(true)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
        [Description("Location of the text to be displayed on the control.")]
        public Point OverlayLocation { get; set; } = new Point(10, 10);

        public VideoSourceCameraWindow(PermissionManager<User> permissionManager, IAgentRepository agentRepository,
            ICameraPermissionRepository cameraPermissionRepository, IPermissionRepository permissionRepository,
            IOperationRepository operationRepository, IGroupMembersRepository groupMembersRepository,
            IVideoSourceRepository videoSourceRepository, ICameraRepository cameraRepository,
            ICameraFunctionRepository cameraFunctionRepository, IPersonalOptionsRepository personalOptionsRepository,
            VideoCaptureSourceCameraInfo videoCaptureSourceCameraInfo, Rectangle rectangle, GridCamera gridCamera)
        {
            InitializeComponent();
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            UpdateStyles();

            this.rectangle = rectangle;
            this.permissionManager = permissionManager;
            //this.agentRepository = agentRepository;
            this.videoSourceRepository = videoSourceRepository;
            this.videoCaptureSourceCameraInfo = videoCaptureSourceCameraInfo;
            this.cameraFunctionRepository = cameraFunctionRepository;
            this.personalOptionsRepository = personalOptionsRepository;
            SetOsdParameters(permissionManager?.CurrentUser?.Tag?.Id ?? 0, videoCaptureSourceCameraInfo?.ServerIp, videoCaptureSourceCameraInfo?.VideoSourceName);
            this.gridCamera = gridCamera;

            permissionSetter = new PermissionSetter(new PermissionSetterDependencies(cameraRepository,
                cameraPermissionRepository, permissionRepository, operationRepository, groupMembersRepository));
            permissionSetter.SetGroups(permissionManager.CurrentUser);

            camera = cameraRepository.Select(gridCamera);

            reconnectTimeout = AppConfig.GetInt32(Database.Constants.VideoSourceCameraWindowReconnectTimeout, 5000);

            if (gridCamera?.Frame ?? false)
            {
                FormBorderStyle = FormBorderStyle.FixedSingle;
            }

            cancellationToken = cancellationTokenSource.Token;
            SetupFrameLossHandler();
        }

        public VideoSourceCameraWindow(CameraLaunchContext cameraLaunchContext)
        {
            if (cameraLaunchContext == null)
            {
                throw new ArgumentNullException(nameof(cameraLaunchContext));
            }

            InitializeComponent();

            cameraFunctionRepository = cameraLaunchContext.ServiceProvider.GetRequiredService<ICameraFunctionRepository>();
            display = cameraLaunchContext.GetDisplay();

            var cameraRepository = cameraLaunchContext.ServiceProvider.GetRequiredService<ICameraRepository>();
            camera = cameraRepository.Select(cameraLaunchContext.CameraId);

            var permission = cameraLaunchContext.CreatePermission(this);
            permissionManager = permission.Item1;
            permissionSetter = permission.Item2;

            //agentRepository = serviceProvider.GetRequiredService<IAgentRepository>();
            videoSourceRepository = cameraLaunchContext.ServiceProvider.GetRequiredService<IVideoSourceRepository>();
            personalOptionsRepository = cameraLaunchContext.ServiceProvider.GetRequiredService<IPersonalOptionsRepository>();
            kBD300ASimulatorServer = new KBD300ASimulatorServer();
            rectangle = display?.Bounds ?? cameraLaunchContext.Rectangle;
            reconnectTimeout = AppConfig.GetInt32(Database.Constants.VideoSourceCameraWindowReconnectTimeout, 5000);
            cameraRegister = cameraLaunchContext.ServiceProvider.GetRequiredService<ICameraRegister>();

            videoCaptureSourceCameraInfo = new VideoCaptureSourceCameraInfo
            {
                ServerIp = cameraLaunchContext.ServerIp,
                VideoSourceName = cameraLaunchContext.VideoCaptureSource,
                GridCamera = null
            };
            SetOsdParameters(cameraLaunchContext.UserId, cameraLaunchContext.ServerIp, cameraLaunchContext.VideoCaptureSource);

            SetupFullscreenPtz(cameraLaunchContext.UserId, cameraLaunchContext.ServerIp, cameraLaunchContext.VideoCaptureSource);

            cancellationToken = cancellationTokenSource.Token;
            SetupFrameLossHandler();

            closeToolStripMenuItem.Text = Lng.Elem("Close");
            //closeToolStripMenuItem.Enabled = permissionManager.HasPermission(WindowManagementPermissions.Close);
        }

        /// <summary>
        /// The frames are not timed one by one (stopping and starting a timer for every frame on the UI thread): a timer
        /// checks how long ago the last one arrived.
        /// </summary>
        private void SetupFrameLossHandler()
        {
            frameTimer = new Timer(FrameCheckInterval)
            {
                AutoReset = true
            };
            frameTimer.Elapsed += FrameTimer_Elapsed;
        }

        private void FrameTimer_Elapsed(object sender, System.Timers.ElapsedEventArgs e)
        {
            var now = Environment.TickCount64;
            if (now - Interlocked.Read(ref lastNewFrameTicks) >= frameTimeout && Interlocked.Exchange(ref signalLost, 1) == 0)
            {
                PostToUi(() =>
                {
                    if (Volatile.Read(ref signalLost) == 1)
                    {
                        mtfCamera.SetImage(Properties.Resources.nosignal, false);
                    }
                });
            }

            // Unchanged frames show that the connection works: reconnecting would not bring new ones.
            if (now - Interlocked.Read(ref lastAnyFrameTicks) >= reconnectTimeout && Interlocked.Exchange(ref reconnecting, 1) == 0)
            {
                ReconnectVideoCapture();
            }
        }

        /// <summary>
        /// Runs the action on the UI thread without waiting for it. Nothing happens once the window is closed.
        /// </summary>
        private bool PostToUi(Action action)
        {
            if (IsDisposed || !IsHandleCreated)
            {
                return false;
            }

            try
            {
                _ = BeginInvoke(action);
                return true;
            }
            catch (Exception ex) when (ex is InvalidOperationException || ex is ObjectDisposedException)
            {
                // The window was closed meanwhile.
                return false;
            }
        }

        private void SetupFullscreenPtz(int userId, string serverIp, string videoCaptureSource)
        {
            kBD300ASimulatorServer.StartPipeServerAsync(Database.Constants.PipeServerName);
            fullScreenCameraMessageHandler = new FullScreenCameraMessageHandler(userId, serverIp, videoCaptureSource, this, display, CameraMode.VideoSource, cameraFunctionRepository, cameraRegister);

            Console.CancelKeyPress += (sender, e) => OnExit();
            Application.ApplicationExit += (sender, e) => OnExit();
            AppDomain.CurrentDomain.ProcessExit += (sender, e) => OnExit();
        }

        private void SetOsdParameters(int userId, string serverIp, string videoCaptureSource)
        {
            var text = personalOptionsRepository.GetCameraName(userId, serverIp, videoCaptureSource);
            var osdSettings = personalOptionsRepository.GetOsdSettings(userId);
            OsdSetter.SetInfo(this, this, gridCamera, osdSettings, Text);
            mtfCamera.Paint += MtfCamera_Paint;
        }

        private void MtfCamera_Paint(object sender, PaintEventArgs e)
        {
            base.OnPaint(e);
            if (!String.IsNullOrEmpty(cameraName))
            {
                var graphics = e.Graphics;
                {
                    //_ = graphics.MeasureString(OverlayText, OverlayFont);
                    graphics.DrawString(cameraName, mtfCamera.Font, OverlayBrush, location);
                    if (frameUnchanged)
                    {
                        graphics.DrawRectangle(red, Bounds);
                    }
                }
            }
        }

        private void StartVideoCaptureImageReceiver()
        {
            if (camera == null)
            {
                throw new ArgumentNullException(nameof(camera));
            }
            var accessResult = permissionManager.HasCameraPermission(camera.PermissionCamera);
            if (accessResult != AccessResult.Allowed)
            {
                mtfCamera.SetImage(Properties.Resources.nosignal, false);
                var message = $"No permission ({accessResult}): {camera} ({camera.PermissionCamera}) - {permissionManager.CurrentUser?.Username} ({permissionManager.CurrentUser?.Id ?? 0})";
                DebugErrorBox.Show(camera.ToString(), "No permission to view this camera.");
                return;
            }

            Task.Run(() =>
            {
                Agent agent = null;
                VideoSource videoSource = null;
                do
                {
                    try
                    {
                        var videoSourceInfo = videoSourceRepository.SelectVideoSourceAndAgentInfoByName(videoCaptureSourceCameraInfo.ServerIp, videoCaptureSourceCameraInfo.VideoSourceName);
                        agent = videoSourceInfo?.Item1;
                        if (agent == null)
                        {
                            ErrorBox.Show(Lng.Elem("General error"), String.Concat(Lng.Elem("Agent not found."), " ", videoCaptureSourceCameraInfo));
                            break;
                        }

                        videoSource = videoSourceInfo?.Item2;
                        if (videoSource == null)
                        {
                            var message = Lng.FormattedElem("VideoSource ({0}) is not registered.", args: videoCaptureSourceCameraInfo);
                            ErrorBox.Show(Lng.Elem("General error"), message);
                            break;
                        }
                    }
                    catch (Exception ex)
                    {
                        DebugErrorBox.Show(ex);
                        WaitBeforeRetry();
                    }
                }
                while (agent == null && !cancellationToken.IsCancellationRequested);

                if (agent == null)
                {
                    return;
                }

                // The token is cancelled only when the window closes: a reconnect after a lost connection runs this loop again.
                while (!cancellationToken.IsCancellationRequested)
                {
                    string password;
                    try
                    {
                        // Read again at every attempt: it may have been changed in the General options meanwhile.
                        password = CameraStreamPassword.Get();
                    }
                    catch (Exception ex)
                    {
                        DebugErrorBox.Show(ex);
                        WaitBeforeRetry();
                        continue;
                    }

                    var client = new MyVideoCaptureClient(agent.ServerIp, videoSource.Port, password);
                    client.FrameUnchanged += VideoCaptureClient_FrameUnchanged;
                    client.FrameArrived += VideoCaptureClient_FrameArrived;
                    try
                    {
                        client.Start();
                    }
                    catch (Exception ex)
                    {
                        UnsubscribeAndStop(client);
                        DebugErrorBox.Show(ex);
                        WaitBeforeRetry();
                        continue;
                    }

                    if (cancellationToken.IsCancellationRequested)
                    {
                        UnsubscribeAndStop(client);
                        return;
                    }

                    videoCaptureClient = client;
                    var now = Environment.TickCount64;
                    Interlocked.Exchange(ref lastNewFrameTicks, now);
                    Interlocked.Exchange(ref lastAnyFrameTicks, now);
                    Volatile.Write(ref reconnecting, 0);
                    frameTimer.Start();
                    return;
                }
            });
        }

        private void VideoCaptureClient_FrameUnchanged(object sender, EventArgs e)
        {
            Interlocked.Exchange(ref lastAnyFrameTicks, Environment.TickCount64);
            frameUnchanged = true;
        }

        /// <summary>
        /// Called when no frame arrived for the reconnect timeout: opens a new connection to the agent.
        /// </summary>
        private void ReconnectVideoCapture()
        {
            Task.Run(() =>
            {
                frameTimer.Stop();
                var client = Interlocked.Exchange(ref videoCaptureClient, null);
                if (client != null)
                {
                    UnsubscribeAndStop(client);
                }

                if (!cancellationToken.IsCancellationRequested)
                {
                    StartVideoCaptureImageReceiver();
                }
            });
        }

        /// <summary>
        /// Waits the reconnect timeout, or less when the window closes.
        /// </summary>
        private void WaitBeforeRetry()
        {
            try
            {
                _ = cancellationToken.WaitHandle.WaitOne(reconnectTimeout);
            }
            catch (ObjectDisposedException)
            {
                // The window is disposed: the loop ends on the cancelled token.
            }
        }

        private void UnsubscribeAndStop(MyVideoCaptureClient client)
        {
            client.FrameUnchanged -= VideoCaptureClient_FrameUnchanged;
            client.FrameArrived -= VideoCaptureClient_FrameArrived;
            try
            {
                client.Stop();
            }
            catch (Exception ex)
            {
                DebugErrorBox.Show(ex);
            }
        }

        private void VideoSourceCameraWindow_Load(object sender, EventArgs e)
        {
            this.SetFormRegion(rectangle);
        }

        private void VideoSourceCameraWindow_Shown(object sender, EventArgs e)
        {
            Initialize();
        }

        private void Initialize()
        {
            if (permissionManager.CurrentUser == null)
            {
                DebugErrorBox.Show(camera?.ToString() ?? videoCaptureSourceCameraInfo.ToString(), "No user is logged in.");
                return;
            }

            if (videoCaptureSourceCameraInfo.IsEmpty())
            {
                try
                {
                    throw new InvalidOperationException("Server and video capture source are not initialized.");
                }
                catch (Exception ex)
                {
                    DebugErrorBox.Show(ex);
                }
            }

            StartVideoCaptureImageReceiver();
        }

        /// <summary>
        /// Runs on the receiving thread, which does not wait for the UI: it leaves the frame for the UI thread and goes on
        /// receiving. When the UI is slower than the frames, it shows the newest one and the frames between are dropped,
        /// so the picture does not lag behind more and more.
        /// </summary>
        private void VideoCaptureClient_FrameArrived(object sender, FrameArrivedEventArgs e)
        {
            var now = Environment.TickCount64;
            Interlocked.Exchange(ref lastNewFrameTicks, now);
            Interlocked.Exchange(ref lastAnyFrameTicks, now);
            frameUnchanged = false;

            Interlocked.Exchange(ref pendingFrame, e.Frame)?.Dispose();
            if (Interlocked.Exchange(ref frameShowPosted, 1) == 0 && !PostToUi(ShowPendingFrame))
            {
                Volatile.Write(ref frameShowPosted, 0);
                Interlocked.Exchange(ref pendingFrame, null)?.Dispose();
            }
        }

        private void ShowPendingFrame()
        {
            // Cleared first: a frame arriving from now on posts a new call.
            Volatile.Write(ref frameShowPosted, 0);
            var frame = Interlocked.Exchange(ref pendingFrame, null);
            if (frame == null)
            {
                return;
            }

            try
            {
                if (IsDisposed || mtfCamera.IsDisposed)
                {
                    frame.Dispose();
                    return;
                }

                Volatile.Write(ref signalLost, 0);

                // The decoded frame belongs to this window, so it is shown without a copy; SetImage disposes the previous one.
                mtfCamera.SetImage(frame, false);
            }
            catch (Exception ex)
            {
                // A frame the picture box shows already is disposed by the next SetImage.
                if (!ReferenceEquals(mtfCamera.Image, frame))
                {
                    frame.Dispose();
                }
                mtfCamera.SetImage(Properties.Resources.nosignal, false);
                DebugErrorBox.Show(ex);
            }
        }

        private void CloseToolStripMenuItem_Click(object sender, EventArgs e)
        {
            this.Exit();
        }

        private void OnExit()
        {
            fullScreenCameraMessageHandler?.ExitVideoSource();
            kBD300ASimulatorServer?.Stop();
            try
            {
                cancellationTokenSource.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }

            frameTimer?.Stop();
            var client = Interlocked.Exchange(ref videoCaptureClient, null);
            if (client != null)
            {
                UnsubscribeAndStop(client);
            }

            Interlocked.Exchange(ref pendingFrame, null)?.Dispose();
        }

        private void VideoSourceCameraWindow_FormClosing(object sender, FormClosingEventArgs e)
        {
            OnExit();
        }
    }
}
