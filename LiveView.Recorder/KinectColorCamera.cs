using SkiaSharp;
using System;
using System.IO;
using System.Runtime.InteropServices;

namespace LiveView.Recorder
{
    /// <summary>
    /// The colour camera of a Kinect for Windows (version 1) through the Kinect runtime 1.8 of Microsoft (Kinect10.dll). Windows does not see it as a webcam,
    /// so it cannot be opened like one. Only one program can use the sensor at a time. Not thread safe.
    /// It cannot be closed: NuiShutdown, which should do it, never returned in the Windows service, and the sensor stayed in use. Only the end of the process
    /// frees the sensor, therefore the recorder uses this class only in a process of its own (<see cref="KinectProcess"/>).
    /// </summary>
    internal sealed class KinectColorCamera
    {
        /// <summary>About 12 images per second come in this size.</summary>
        private const int Width = 1280;
        private const int Height = 960;
        private const int BytesPerPixel = 4;
        private const int JpegQuality = 85;

        private const int FramesInRuntime = 2;
        private const uint UsesColor = 0x00000002;
        private const int ColorImage = 1;
        private const int Resolution1280x960 = 3;
        private const int NoFrameYet = unchecked((int)0x83010001);

        // IUnknown has 3 methods, BufferLen and Pitch come before LockRect.
        private const int LockRectSlot = 5;
        private const int UnlockRectSlot = 7;

        private IntPtr stream;

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int LockRectMethod(IntPtr texture, uint level, out LockedRect lockedRect, IntPtr rect, uint flags);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int UnlockRectMethod(IntPtr texture, uint level);

        public void Open()
        {
            if (stream != IntPtr.Zero)
            {
                return;
            }

            try
            {
                Check(NuiInitialize(UsesColor), "the Kinect cannot be opened");
                Check(NuiImageStreamOpen(ColorImage, Resolution1280x960, 0, FramesInRuntime, IntPtr.Zero, out stream), "the Kinect does not send its picture");
            }
            catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException || ex is BadImageFormatException)
            {
                throw new IOException("the Kinect for Windows Runtime 1.8 of Microsoft is not installed", ex);
            }
        }

        public byte[] Read(TimeSpan timeout)
        {
            if (stream == IntPtr.Zero)
            {
                throw new InvalidOperationException("The Kinect is not open.");
            }

            var result = NuiImageStreamGetNextFrame(stream, (uint)timeout.TotalMilliseconds, out var frame);
            if (result == NoFrameYet)
            {
                return null;
            }

            Check(result, "the Kinect sends no image");
            byte[] pixels;
            try
            {
                pixels = CopyPixels(Marshal.PtrToStructure<ImageFrame>(frame).Texture);
            }
            finally
            {
                _ = NuiImageStreamReleaseFrame(stream, frame);
            }

            return ToJpeg(pixels, Width, Height);
        }

        /// <summary>The sensor sends a mirror image (it was made for games): the letters in it could not be read.</summary>
        /// <param name="pixels">Blue, green, red and an unused byte. Its rows are changed.</param>
        internal static byte[] ToJpeg(byte[] pixels, int width, int height)
        {
            var row = MemoryMarshal.Cast<byte, uint>(pixels.AsSpan());
            for (var y = 0; y < height; y++)
            {
                row.Slice(y * width, width).Reverse();
            }

            var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque);
            using (var image = SKImage.FromPixelCopy(info, pixels, width * BytesPerPixel))
            using (var jpeg = image.Encode(SKEncodedImageFormat.Jpeg, JpegQuality))
            {
                return jpeg.ToArray();
            }
        }

        private static byte[] CopyPixels(IntPtr texture)
        {
            Check(GetMethod<LockRectMethod>(texture, LockRectSlot)(texture, 0, out var rect, IntPtr.Zero, 0), "the Kinect sends an image that cannot be read");
            try
            {
                const int rowLength = Width * BytesPerPixel;
                if (rect.Pitch < rowLength || rect.Size < rect.Pitch * Height)
                {
                    throw new IOException("the Kinect sends an image of an unexpected size");
                }

                var result = new byte[rowLength * Height];
                for (var row = 0; row < Height; row++)
                {
                    Marshal.Copy(IntPtr.Add(rect.Bits, row * rect.Pitch), result, row * rowLength, rowLength);
                }

                return result;
            }
            finally
            {
                _ = GetMethod<UnlockRectMethod>(texture, UnlockRectSlot)(texture, 0);
            }
        }

        private static T GetMethod<T>(IntPtr comObject, int slot) where T : Delegate
        {
            var table = Marshal.ReadIntPtr(comObject);
            return Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(table, slot * IntPtr.Size));
        }

        private static void Check(int result, string problem)
        {
            if (result < 0)
            {
                throw new IOException($"{problem}: {GetReason(result)}", result);
            }
        }

        internal static string GetReason(int result)
        {
            switch (unchecked((uint)result))
            {
                case 0x80070015: // E_NUI_DEVICE_NOT_READY
                case 0x83010015: // E_NUI_NOTREADY
                    return "it is not ready";
                case 0x8007048F: // E_NUI_DEVICE_NOT_CONNECTED
                case 0x83010014: // E_NUI_NOTCONNECTED
                    return "it is not connected";
                case 0x83010007: // E_NUI_INSUFFICIENTBANDWIDTH
                    return "other devices need too much of its USB controller";
                case 0x83010009: // E_NUI_DEVICE_IN_USE
                    return "another program uses it";
                case 0x8301027F: // E_NUI_NOTPOWERED
                    return "its power supply is not connected";
                case 0x80004005: // E_FAIL, also when the program that uses it runs in another Windows session: the service and the programs of a user are never in the same one.
                    return "another program may use it, or its driver does not run, error 0x80004005";
                default:
                    return $"error 0x{result:X8}";
            }
        }

        [DllImport("Kinect10.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int NuiInitialize(uint flags);

        [DllImport("Kinect10.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int NuiImageStreamOpen(int imageType, int resolution, uint frameFlags, uint frameLimit, IntPtr nextFrameEvent, out IntPtr stream);

        [DllImport("Kinect10.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int NuiImageStreamGetNextFrame(IntPtr stream, uint milliseconds, out IntPtr frame);

        [DllImport("Kinect10.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int NuiImageStreamReleaseFrame(IntPtr stream, IntPtr frame);

        /// <summary>The start of NUI_IMAGE_FRAME.</summary>
        [StructLayout(LayoutKind.Sequential)]
        private struct ImageFrame
        {
            public long TimeStamp;
            public uint FrameNumber;
            public int ImageType;
            public int Resolution;
            public IntPtr Texture;
        }

        /// <summary>NUI_LOCKED_RECT</summary>
        [StructLayout(LayoutKind.Sequential)]
        private struct LockedRect
        {
            public int Pitch;
            public int Size;
            public IntPtr Bits;
        }
    }
}
