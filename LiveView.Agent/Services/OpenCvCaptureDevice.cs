using OpenCvSharp;
using System;
using System.Globalization;

namespace LiveView.Agent.Services
{
    /// <summary>A webcam or a stream, read with OpenCV.</summary>
    public sealed class OpenCvCaptureDevice : ICaptureDevice
    {
        private const int JpegQuality = 90;
        private const string HardwareTransforms = "OPENCV_VIDEOIO_MSMF_ENABLE_HW_TRANSFORMS";

        /// <param name="name">The number of the webcam or the URL of the stream.</param>
        public OpenCvCaptureDevice(string name)
        {
            Name = name;
        }

        /// <summary>With the hardware transforms of Media Foundation a webcam opens in more than 10 seconds, without them in one. Call it before anything else of OpenCV.</summary>
        public static void OpenWebcamsFast()
        {
            if (Environment.GetEnvironmentVariable(HardwareTransforms) == null)
            {
                Environment.SetEnvironmentVariable(HardwareTransforms, "0");
            }
        }

        public string Name { get; }

        /// <summary>The same object while the device is closed too: the pan, tilt and zoom commands use it, they do nothing then.</summary>
        public VideoCapture VideoCapture { get; } = new VideoCapture();

        public bool Open()
        {
            try
            {
                return Int32.TryParse(Name, NumberStyles.None, CultureInfo.InvariantCulture, out var index) ? VideoCapture.Open(index) : VideoCapture.Open(Name);
            }
            catch (Exception ex) when (ex is OpenCVException || ex is OpenCvSharpException)
            {
                return false;
            }
        }

        public byte[] Read()
        {
            try
            {
                using (var frame = new Mat())
                {
                    return VideoCapture.Read(frame) && !frame.Empty() ? frame.ToBytes(".jpg", new ImageEncodingParam(ImwriteFlags.JpegQuality, JpegQuality)) : null;
                }
            }
            catch (Exception ex) when (ex is OpenCVException || ex is OpenCvSharpException)
            {
                return null;
            }
        }

        public void Close()
        {
            VideoCapture.Release();
        }

        public void Dispose()
        {
            VideoCapture.Dispose();
        }
    }
}
