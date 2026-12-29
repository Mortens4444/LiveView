using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using OpenCvSharp;
using System;
using System.IO;
using System.Linq;
using System.Reflection;

namespace LiveView.Depth
{
    /// <summary>Estimates from one picture what is nearer and what is farther, with the Depth Anything V2 model (see Resources\SOURCE.md).</summary>
    internal sealed class DepthEstimator : IDisposable
    {
        /// <summary>The longer side of the input. It has to be a multiple of <see cref="PatchSize"/>.</summary>
        private const int InputSize = 518;
        private const int PatchSize = 14;

        // The average and the deviation of the colors (red, green, blue) the model was taught with.
        private static readonly float[] Mean = { 0.485f, 0.456f, 0.406f };
        private static readonly float[] Deviation = { 0.229f, 0.224f, 0.225f };

        private readonly InferenceSession session;

        public DepthEstimator(int threads)
        {
            using (var options = new SessionOptions { IntraOpNumThreads = threads, InterOpNumThreads = 1, LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR })
            using (var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("depth.onnx"))
            using (var model = new MemoryStream())
            {
                // The threads do not use the processor while they are waiting.
                options.AddSessionConfigEntry("session.intra_op.allow_spinning", "0");
                resource.CopyTo(model);
                session = new InferenceSession(model.ToArray(), options);
            }
        }

        public void Dispose()
        {
            session.Dispose();
        }

        /// <returns>The closeness of the points: 1 / distance, multiplied by and increased with unknown numbers. Its size is smaller than the one of the picture.</returns>
        public Mat Estimate(Mat picture)
        {
            var scale = (double)InputSize / Math.Max(picture.Width, picture.Height);
            var size = new Size(RoundToPatch(picture.Width * scale), RoundToPatch(picture.Height * scale));
            var tensor = new DenseTensor<float>(new[] { 1, 3, size.Height, size.Width });
            using (var scaled = picture.Resize(size, 0, 0, scale < 1 ? InterpolationFlags.Area : InterpolationFlags.Cubic))
            {
                scaled.GetArray(out Vec3b[] pixels);
                var values = tensor.Buffer.Span;
                for (var i = 0; i < pixels.Length; i++)
                {
                    // The colors are in the opposite order in OpenCV.
                    values[i] = (pixels[i].Item2 / 255f - Mean[0]) / Deviation[0];
                    values[pixels.Length + i] = (pixels[i].Item1 / 255f - Mean[1]) / Deviation[1];
                    values[2 * pixels.Length + i] = (pixels[i].Item0 / 255f - Mean[2]) / Deviation[2];
                }
            }

            using (var outputs = session.Run(new[] { NamedOnnxValue.CreateFromTensor(session.InputMetadata.Keys.Single(), tensor) }))
            {
                var output = outputs.First().AsTensor<float>();
                var result = new Mat(output.Dimensions[^2], output.Dimensions[^1], MatType.CV_32FC1);
                result.SetArray(output.ToArray());
                return result;
            }
        }

        private static int RoundToPatch(double length)
        {
            return Math.Max(1, (int)Math.Round(length / PatchSize)) * PatchSize;
        }
    }
}
