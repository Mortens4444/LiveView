using OpenCvSharp;
using System;
using System.IO;
using System.Runtime.InteropServices;

namespace LiveView.FaceMatch
{
    /// <summary>
    /// MediaPipe's Face Landmarker on a square round the face. MediaPipe sends usage metrics (not the pictures) to Google, so this is only made when the user asked for it.
    /// </summary>
    internal sealed class FaceLandmarker : IDisposable
    {
        private const double Side = 2.2; // the square's side, of the face box's bigger side
        private const int Size = 512;

        private IntPtr landmarker;

        public FaceLandmarker()
        {
            var model = Path.Combine(AppContext.BaseDirectory, "mediapipe", "face_landmarker.task");
            var path = Marshal.StringToCoTaskMemUTF8(model);
            try
            {
                var options = new MediaPipeNative.Options
                {
                    Base = new MediaPipeNative.BaseOptions { ModelAssetPath = path, FileDescriptor = -1, HostSystem = MediaPipeNative.Windows },
                    RunningMode = MediaPipeNative.ImageMode,
                    NumFaces = 1,
                    MinDetectionConfidence = 0.3f,
                    MinPresenceConfidence = 0.3f,
                    MinTrackingConfidence = 0.5f,
                    OutputTransformationMatrixes = true
                };
                var status = MediaPipeNative.MpFaceLandmarkerCreate(ref options, out landmarker, out var error);
                MediaPipeNative.Check(status, error);
            }
            finally
            {
                Marshal.FreeCoTaskMem(path);
            }
        }

        public void Dispose()
        {
            if (landmarker != IntPtr.Zero)
            {
                MediaPipeNative.Check(MediaPipeNative.MpFaceLandmarkerClose(landmarker, out var error), error);
                landmarker = IntPtr.Zero;
            }
        }

        /// <returns>Null when no face points are found.</returns>
        public FaceShape Read(Mat picture, Face face)
        {
            var side = Side * Math.Max(face.Box.Width, face.Box.Height);
            var left = (int)Math.Round(face.Box.X + (face.Box.Width / 2) - (side / 2));
            var top = (int)Math.Round(face.Box.Y + (face.Box.Height / 2) - (side / 2));
            var length = (int)Math.Round(face.Box.X + (face.Box.Width / 2) + (side / 2)) - left;
            using (var square = new Mat(length, length, MatType.CV_8UC3, Scalar.Black))
            using (var rgb = new Mat())
            {
                var inside = new Rect(left, top, length, length) & new Rect(0, 0, picture.Width, picture.Height);
                using (var from = new Mat(picture, inside))
                using (var to = new Mat(square, new Rect(inside.X - left, inside.Y - top, inside.Width, inside.Height)))
                {
                    from.CopyTo(to);
                }

                Cv2.CvtColor(square, rgb, ColorConversionCodes.BGR2RGB);
                var pixels = new byte[length * length * 3];
                Marshal.Copy(rgb.Data, pixels, 0, pixels.Length);
                return Detect(LanczosResize.Square(pixels, length, Size), (double)length / Size);
            }
        }

        private FaceShape Detect(byte[] pixels, double scale)
        {
            var status = MediaPipeNative.MpImageCreateFromUint8Data(MediaPipeNative.Srgb, Size, Size, pixels, pixels.Length, out var image, out var error);
            MediaPipeNative.Check(status, error);
            try
            {
                status = MediaPipeNative.MpFaceLandmarkerDetectImage(landmarker, image, IntPtr.Zero, out var result, out error);
                MediaPipeNative.Check(status, error);
                try
                {
                    if (result.LandmarksCount == 0 || result.MatrixesCount == 0)
                    {
                        return null;
                    }

                    var list = Marshal.PtrToStructure<MediaPipeNative.PointList>(result.Landmarks);
                    var points = new double[list.Count][];
                    var xyz = new float[3];
                    for (var i = 0; i < points.Length; i++)
                    {
                        Marshal.Copy(IntPtr.Add(list.Points, i * MediaPipeNative.PointSize), xyz, 0, 3);
                        points[i] = new[] { xyz[0] * Size * scale, xyz[1] * Size * scale, xyz[2] * Size * scale };
                    }

                    var matrix = Marshal.PtrToStructure<MediaPipeNative.Matrix>(result.Matrixes);
                    var values = new float[matrix.Rows * matrix.Columns];
                    Marshal.Copy(matrix.Data, values, 0, values.Length);
                    var (yaw, pitch) = FaceShape.Angles(values);
                    return new FaceShape { Yaw = yaw, Pitch = pitch, Ratios = FaceShape.RatiosOf(points) };
                }
                finally
                {
                    MediaPipeNative.MpFaceLandmarkerCloseResult(ref result);
                }
            }
            finally
            {
                MediaPipeNative.MpImageFree(image);
            }
        }
    }
}
