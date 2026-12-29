using Android.Content;
using Android.Graphics;
using Android.Hardware.Camera2;
using Android.Hardware.Camera2.Params;
using Android.Media;
using Android.OS;
using Android.Views;
using LiveView.Agent.Maui.Interfaces;
using LiveView.Agent.Maui.Services;

namespace LiveView.Agent.Maui;

/// <summary>
/// A camera of the phone without a preview: it works while the phone is locked too, if <see cref="CameraService"/> is running.
/// </summary>
internal sealed class BackgroundCamera : IPhoneCameraDevice
{
    private const int LongerSide = 1280;
    private const int ShorterSide = 720;

    /// <summary>
    /// The phone is held upright, sideways or upside down when it is not farther from it than this many degrees. In between the last one stays.
    /// </summary>
    private const int DirectionTolerance = 35;

    private static readonly TimeSpan OpenTimeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The first pictures of a camera are too dark or too bright.
    /// </summary>
    private static readonly TimeSpan ExposureDelay = TimeSpan.FromMilliseconds(700);

    private volatile Session? session;

    /// <summary>
    /// How many degrees the phone is turned clockwise from its upright position, negative until it is known.
    /// </summary>
    private volatile int phoneRotation = -1;

    public bool ClosesUnwatched => true;

    public bool IsLost => session?.IsLost == true;

    public async Task<string?> OpenAsync(PhoneCamera camera)
    {
        await CloseAsync();
        if (phoneRotation < 0)
        {
            phoneRotation = GetDisplayRotation();
        }

        var opened = new Session(camera.Info.DeviceId, rotation => phoneRotation = rotation);
        try
        {
            await opened.OpenAsync().WaitAsync(OpenTimeout);
            if (await opened.TakePictureAsync(CancellationToken.None) == null)
            {
                await opened.CloseAsync();
                return "it sends no picture";
            }
        }
        catch (Exception ex)
        {
            await opened.CloseAsync();
            return ex is TimeoutException ? "it does not answer" : ex.Message;
        }

        await Task.Delay(ExposureDelay);
        session = opened;
        return null;
    }

    public Task CloseAsync()
    {
        var closed = session;
        session = null;
        return closed == null ? Task.CompletedTask : closed.CloseAsync();
    }

    public async Task<byte[]?> CaptureAsync(int longerSide, bool compress, CancellationToken token)
    {
        if (session is not Session opened || await opened.TakePictureAsync(token).ConfigureAwait(false) is not YuvPicture picture)
        {
            return null;
        }

        var bitmap = picture.ToBitmap(opened.GetPictureRotation(phoneRotation));
        try
        {
            var scale = (float)longerSide / Math.Max(bitmap.Width, bitmap.Height);
            if (scale < 1)
            {
                var smaller = Bitmap.CreateScaledBitmap(bitmap, (int)MathF.Round(bitmap.Width * scale), (int)MathF.Round(bitmap.Height * scale), true)!;
                bitmap.Recycle();
                bitmap.Dispose();
                bitmap = smaller;
            }

            return PictureEncoder.Encode(bitmap, compress);
        }
        finally
        {
            bitmap.Recycle();
            bitmap.Dispose();
        }
    }

    private static int GetDisplayRotation()
    {
        // The display is turned to the opposite direction, so that it stays upright.
        return DeviceDisplay.Current.MainDisplayInfo.Rotation switch
        {
            DisplayRotation.Rotation90 => 270,
            DisplayRotation.Rotation180 => 180,
            DisplayRotation.Rotation270 => 90,
            _ => 0
        };
    }

    /// <summary>
    /// An open camera. Its events come on a thread of its own.
    /// </summary>
    private sealed class Session : Java.Lang.Object, ImageReader.IOnImageAvailableListener
    {
        private static readonly TimeSpan PictureTimeout = TimeSpan.FromSeconds(3);

        private readonly string cameraId;
        private readonly Action<int> phoneTurned;
        private readonly CameraManager manager;
        private readonly HandlerThread thread = new("BackgroundCamera");
        private readonly TaskCompletionSource<CameraDevice> deviceOpened = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<CameraCaptureSession> captureStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly object sync = new();
        private Handler? handler;
        private int sensorRotation;
        private bool isFront;
        private RotationListener? rotationListener;
        private ImageReader? reader;
        private CameraDevice? device;
        private TaskCompletionSource<YuvPicture?>? request;
        private bool isClosed;
        private volatile bool isLost;

        public Session(string cameraId, Action<int> phoneTurned)
        {
            this.cameraId = cameraId;
            this.phoneTurned = phoneTurned;
            manager = (CameraManager)Android.App.Application.Context.GetSystemService(Context.CameraService)!;
        }

        public bool IsLost => isLost;

        public async Task OpenAsync()
        {
            thread.Start();
            handler = new Handler(thread.Looper!);
            var properties = manager.GetCameraCharacteristics(cameraId);
            sensorRotation = ((Java.Lang.Integer?)properties.Get(CameraCharacteristics.SensorOrientation!))?.IntValue() ?? 0;
            isFront = ((Java.Lang.Integer?)properties.Get(CameraCharacteristics.LensFacing!))?.IntValue() == (int)LensFacing.Front;
            var size = SelectSize((StreamConfigurationMap)properties.Get(CameraCharacteristics.ScalerStreamConfigurationMap!)!);
            rotationListener = new RotationListener(phoneTurned);
            if (rotationListener.CanDetectOrientation())
            {
                rotationListener.Enable();
            }

            // Two pictures: the one that is being copied, and the next one.
            reader = ImageReader.NewInstance(size.Width, size.Height, ImageFormatType.Yuv420888, 2);
            reader.SetOnImageAvailableListener(this, handler);
            manager.OpenCamera(cameraId, new DeviceCallback(this), handler);
            var opened = await deviceOpened.Task;

            var settings = opened.CreateCaptureRequest(CameraTemplate.Preview)!;
            settings.AddTarget(reader.Surface!);
#pragma warning disable CA1422, CS0618
            opened.CreateCaptureSession([reader.Surface!], new CaptureCallback(this), handler);
#pragma warning restore CA1422, CS0618
            var started = await captureStarted.Task;
            started.SetRepeatingRequest(settings.Build()!, null, handler);
        }

        /// <returns>Null when the camera was closed meanwhile, or it does not send pictures.</returns>
        public async Task<YuvPicture?> TakePictureAsync(CancellationToken token)
        {
            var next = new TaskCompletionSource<YuvPicture?>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (sync)
            {
                if (isClosed || isLost)
                {
                    return null;
                }

                request?.TrySetResult(null);
                request = next;
            }

            try
            {
                return await next.Task.WaitAsync(PictureTimeout, token).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                return null;
            }
        }

        /// <returns>How many degrees its pictures have to be turned clockwise to be upright.</returns>
        public int GetPictureRotation(int phoneRotation)
        {
            return (sensorRotation + (isFront ? -phoneRotation : phoneRotation) + 360) % 360;
        }

        public void OnImageAvailable(ImageReader? reader)
        {
            try
            {
                // Every picture has to be taken away, otherwise the camera stops.
                using var image = reader?.AcquireLatestImage();
                if (image == null)
                {
                    return;
                }

                TaskCompletionSource<YuvPicture?>? waiting;
                lock (sync)
                {
                    waiting = request;
                    request = null;
                }

                waiting?.TrySetResult(new YuvPicture(image));
                image.Close();
            }
            catch (Java.Lang.IllegalStateException)
            {
                // The camera has just been closed.
            }
        }

        /// <summary>
        /// Another camera can only be opened when this is done.
        /// </summary>
        public Task CloseAsync()
        {
            lock (sync)
            {
                if (isClosed)
                {
                    return closed.Task;
                }

                isClosed = true;
                request?.TrySetResult(null);
                request = null;
            }

            rotationListener?.Disable();

            // On the thread of the events: a picture may be just being copied from the memory of the reader.
            if (handler?.Post(CloseCamera) != true)
            {
                CloseCamera();
            }

            return closed.Task;
        }

        private void CloseCamera()
        {
            device?.Close();
            reader?.Close();
            thread.QuitSafely();
            closed.TrySetResult();
        }

        private void OnOpened(CameraDevice opened)
        {
            lock (sync)
            {
                if (!isClosed)
                {
                    device = opened;
                    deviceOpened.TrySetResult(opened);
                    return;
                }
            }

            // It was given up meanwhile.
            opened.Close();
        }

        private void OnLost(CameraDevice lost, string reason)
        {
            isLost = true;
            lost.Close();
            deviceOpened.TrySetException(new InvalidOperationException(reason));
            captureStarted.TrySetException(new InvalidOperationException(reason));
            lock (sync)
            {
                request?.TrySetResult(null);
                request = null;
            }
        }

        private static Android.Util.Size SelectSize(StreamConfigurationMap map)
        {
            var sizes = map.GetOutputSizes((int)ImageFormatType.Yuv420888)!;

            // The nearest one to the size of the preview; the shape is more important than the number of the pixels.
            return sizes.MinBy(size => Math.Abs(size.Width - LongerSide) + 3 * Math.Abs(size.Height * LongerSide / size.Width - ShorterSide))!;
        }

        private sealed class DeviceCallback(Session session) : CameraDevice.StateCallback
        {
            public override void OnOpened(CameraDevice camera)
            {
                session.OnOpened(camera);
            }

            public override void OnDisconnected(CameraDevice camera)
            {
                session.OnLost(camera, "another app uses it");
            }

            public override void OnError(CameraDevice camera, CameraError error)
            {
                session.OnLost(camera, error.ToString());
            }
        }

        private sealed class CaptureCallback(Session session) : CameraCaptureSession.StateCallback
        {
            public override void OnConfigured(CameraCaptureSession started)
            {
                session.captureStarted.TrySetResult(started);
            }

            public override void OnConfigureFailed(CameraCaptureSession failed)
            {
                session.captureStarted.TrySetException(new InvalidOperationException("the picture size is not supported"));
            }
        }

        private sealed class RotationListener(Action<int> phoneTurned) : OrientationEventListener(Android.App.Application.Context)
        {
            public override void OnOrientationChanged(int orientation)
            {
                // Unknown when the phone lies flat.
                if (orientation == OrientationUnknown)
                {
                    return;
                }

                var nearest = (orientation + 45) / 90 * 90;
                if (Math.Abs(orientation - nearest) <= DirectionTolerance)
                {
                    phoneTurned(nearest % 360);
                }
            }
        }
    }
}
