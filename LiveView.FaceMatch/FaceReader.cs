using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using OpenCvSharp;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace LiveView.FaceMatch
{
    /// <summary>Finds the faces (YuNet) and reads each one's 128 numbers (SFace).</summary>
    internal sealed class FaceReader : IDisposable
    {
        private const int MaxSide = 1600; // a bigger picture is looked at this big
        private const int MinSide = 400; // a smaller one is enlarged to this
        private const float Lowest = 0.6f; // YuNet's score of a face
        private const int Most = 8;

        private readonly string detectorFile;
        private readonly InferenceSession recognizer;

        public FaceReader()
        {
            detectorFile = Path.Combine(Path.GetTempPath(), $"LiveView.yunet.{Environment.ProcessId}.onnx");
            File.WriteAllBytes(detectorFile, Resource("yunet.onnx"));
            using (var options = new SessionOptions { LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR }) // the model's harmless warnings would fill LiveView's log
            {
                recognizer = new InferenceSession(Resource("sface.onnx"), options);
            }
        }

        public static byte[] Resource(string name)
        {
            using (var stream = typeof(FaceReader).Assembly.GetManifestResourceStream(name))
            using (var memory = new MemoryStream())
            {
                stream.CopyTo(memory);
                return memory.ToArray();
            }
        }

        public void Dispose()
        {
            recognizer.Dispose();
            try
            {
                File.Delete(detectorFile);
            }
            catch (IOException)
            {
                // It stays in the temporary folder.
            }
        }

        /// <returns>The biggest face first.</returns>
        public List<Face> Find(Mat picture)
        {
            var scale = Math.Min((double)MaxSide / Math.Max(picture.Width, picture.Height), Math.Max(1.0, (double)MinSide / Math.Max(picture.Width, picture.Height)));
            using (var seen = new Mat())
            {
                Cv2.Resize(picture, seen, new Size((int)Math.Round(picture.Width * scale), (int)Math.Round(picture.Height * scale)), 0, 0, scale < 1 ? InterpolationFlags.Area : InterpolationFlags.Cubic);
                using (var detector = FaceDetectorYN.Create(detectorFile, String.Empty, seen.Size(), Lowest, 0.3f, 5000))
                using (var found = new Mat())
                {
                    detector.Detect(seen, found);
                    var faces = new List<Face>();
                    for (var row = 0; row < found.Rows; row++)
                    {
                        double At(int column) => found.At<float>(row, column);
                        faces.Add(new Face
                        {
                            Box = new Rect2d(At(0) / scale, At(1) / scale, At(2) / scale, At(3) / scale),
                            Points = Enumerable.Range(0, 5).Select(i => new Point2d(At(4 + (2 * i)) / scale, At(5 + (2 * i)) / scale)).ToArray(),
                            Score = At(14)
                        });
                    }

                    return faces.OrderByDescending(face => face.Box.Width * face.Box.Height).Take(Most).ToList();
                }
            }
        }

        /// <summary>The face's numbers, of unit length: the aligned crop's and its mirror image's together.</summary>
        public float[] Feature(Mat crop)
        {
            using (var mirrored = new Mat())
            {
                Cv2.Flip(crop, mirrored, FlipMode.Y);
                var sum = Run(crop);
                var other = Run(mirrored);
                for (var i = 0; i < sum.Length; i++)
                {
                    sum[i] += other[i];
                }

                var length = Math.Max(Math.Sqrt(sum.Sum(value => (double)value * value)), 1e-9);
                return sum.Select(value => (float)(value / length)).ToArray();
            }
        }

        public static FaceMeasures Measure(Mat crop, Face face)
        {
            using (var grey = new Mat())
            using (var laplacian = new Mat())
            {
                Cv2.CvtColor(crop, grey, ColorConversionCodes.BGR2GRAY);
                Cv2.Laplacian(grey, laplacian, MatType.CV_64FC1);
                Cv2.MeanStdDev(grey, out var light, out var contrast);
                Cv2.MeanStdDev(laplacian, out _, out var sharpness);
                return new FaceMeasures
                {
                    Eyes = face.Points[0].DistanceTo(face.Points[1]),
                    Sharpness = sharpness.Val0 * sharpness.Val0,
                    Light = light.Val0,
                    Contrast = contrast.Val0,
                    Score = face.Score
                };
            }
        }

        /// <summary>A square of the face for the window: a bit wider than the box, turned upright.</summary>
        public static byte[] View(Mat picture, Face face, int side = 256, double margin = 1.6)
        {
            var roll = Math.Atan2(face.Points[1].Y - face.Points[0].Y, face.Points[1].X - face.Points[0].X) * 180 / Math.PI;
            var centre = new Point2f((float)(face.Box.X + (face.Box.Width / 2)), (float)(face.Box.Y + (face.Box.Height / 2)));
            using (var transform = Cv2.GetRotationMatrix2D(centre, roll, side / (margin * Math.Max(face.Box.Width, face.Box.Height))))
            using (var result = new Mat())
            {
                transform.Set(0, 2, transform.At<double>(0, 2) + (side / 2.0) - centre.X);
                transform.Set(1, 2, transform.At<double>(1, 2) + (side / 2.0) - centre.Y);
                Cv2.WarpAffine(picture, result, transform, new Size(side, side), InterpolationFlags.Cubic, BorderTypes.Replicate);
                return result.ImEncode(".png");
            }
        }

        /// <summary>SFace takes the picture as red, green, blue numbers of 0-255.</summary>
        private float[] Run(Mat crop)
        {
            var tensor = new DenseTensor<float>(new[] { 1, 3, FaceAlignment.Side, FaceAlignment.Side });
            for (var y = 0; y < FaceAlignment.Side; y++)
            {
                for (var x = 0; x < FaceAlignment.Side; x++)
                {
                    var pixel = crop.At<Vec3b>(y, x);
                    tensor[0, 0, y, x] = pixel.Item2;
                    tensor[0, 1, y, x] = pixel.Item1;
                    tensor[0, 2, y, x] = pixel.Item0;
                }
            }

            var name = recognizer.InputMetadata.Keys.First();
            using (var results = recognizer.Run(new[] { NamedOnnxValue.CreateFromTensor(name, tensor) }))
            {
                return results.First().AsEnumerable<float>().ToArray();
            }
        }
    }
}
