using LiveView.Dto;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;

namespace LiveView.Services.LicensePlates
{
    /// <summary>
    /// Finds and reads the license plates on a picture, on this computer: the first model finds the plates, the second one reads them.
    /// The models are embedded resources (Resources\LicensePlates, see SOURCE.md there). Not thread safe.
    /// </summary>
    public sealed class LicensePlateReader : IDisposable
    {
        private const float MinPlateScore = 0.4f;

        /// <summary>The characters of the reader model; the last one means that there is no character in the place.</summary>
        private const string Alphabet = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ_";
        private const int MaxPlateLength = 10;
        private const int PlateWidth = 128;
        private const int PlateHeight = 64;

        /// <summary>Part of the size of the picture. Videos may have a thin border.</summary>
        private const double EdgeMargin = 0.02;

        /// <summary>The columns of the detector: batch, left, top, right, bottom, class, score.</summary>
        private const int DetectionColumns = 7;

        /// <summary>The recognition runs beside the camera windows: it must not take the whole processor.</summary>
        private const int Threads = 2;

        private readonly InferenceSession detector;
        private readonly InferenceSession reader;
        private readonly int detectorSize;

        public LicensePlateReader()
        {
            using (var options = new SessionOptions { IntraOpNumThreads = Threads, InterOpNumThreads = 1, LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR })
            {
                detector = new InferenceSession(GetModel("detector.onnx"), options);
                reader = new InferenceSession(GetModel("reader.onnx"), options);
            }

            detectorSize = detector.InputMetadata.Values.Single().Dimensions[3];
        }

        public void Dispose()
        {
            detector.Dispose();
            reader.Dispose();
        }

        /// <summary>The plates of the picture that have at least one readable character.</summary>
        public IReadOnlyList<LicensePlateReading> Read(Bitmap picture)
        {
            return FindPlates(picture)
                .Select(bounds => ReadPlate(picture, bounds))
                .Where(reading => reading.LicensePlate.Length > 0)
                .ToList();
        }

        private List<Rectangle> FindPlates(Bitmap picture)
        {
            // The picture is scaled into a square, with grey bars beside it.
            var scale = Math.Min((float)detectorSize / picture.Width, (float)detectorSize / picture.Height);
            var width = (int)Math.Round(picture.Width * scale);
            var height = (int)Math.Round(picture.Height * scale);
            var left = (detectorSize - width) / 2;
            var top = (detectorSize - height) / 2;
            var pixels = GetPixels(picture, new Rectangle(0, 0, picture.Width, picture.Height), detectorSize, detectorSize, new Rectangle(left, top, width, height));

            // Red, green and blue planes, 0-1.
            var planeLength = detectorSize * detectorSize;
            var input = new float[3 * planeLength];
            for (var i = 0; i < planeLength; i++)
            {
                input[i] = pixels[i * 3] / 255f;
                input[planeLength + i] = pixels[i * 3 + 1] / 255f;
                input[2 * planeLength + i] = pixels[i * 3 + 2] / 255f;
            }

            var result = new List<Rectangle>();
            var tensor = new DenseTensor<float>(input, new[] { 1, 3, detectorSize, detectorSize });
            using (var outputs = detector.Run(new[] { NamedOnnxValue.CreateFromTensor(detector.InputMetadata.Keys.Single(), tensor) }))
            {
                var detections = outputs.First().AsEnumerable<float>().ToArray();
                for (var row = 0; row + DetectionColumns <= detections.Length; row += DetectionColumns)
                {
                    if (detections[row + 6] < MinPlateScore)
                    {
                        continue;
                    }

                    var bounds = Rectangle.FromLTRB(
                        (int)((detections[row + 1] - left) / scale),
                        (int)((detections[row + 2] - top) / scale),
                        (int)Math.Ceiling((detections[row + 3] - left) / scale),
                        (int)Math.Ceiling((detections[row + 4] - top) / scale));
                    bounds.Intersect(new Rectangle(0, 0, picture.Width, picture.Height));
                    if (bounds.Width > 0 && bounds.Height > 0)
                    {
                        result.Add(bounds);
                    }
                }
            }

            return result;
        }

        private LicensePlateReading ReadPlate(Bitmap picture, Rectangle bounds)
        {
            var pixels = GetPixels(picture, bounds, PlateWidth, PlateHeight, new Rectangle(0, 0, PlateWidth, PlateHeight));
            var tensor = new DenseTensor<byte>(pixels, new[] { 1, PlateHeight, PlateWidth, 3 });
            using (var outputs = reader.Run(new[] { NamedOnnxValue.CreateFromTensor(reader.InputMetadata.Keys.Single(), tensor) }))
            {
                var output = outputs.FirstOrDefault(value => value.Name == "plate") ?? outputs.First();
                var probabilities = output.AsEnumerable<float>().ToArray();
                var characters = new List<char>();
                var confidence = 1f;
                for (var place = 0; place < MaxPlateLength; place++)
                {
                    var best = 0;
                    for (var i = 1; i < Alphabet.Length; i++)
                    {
                        if (probabilities[place * Alphabet.Length + i] > probabilities[place * Alphabet.Length + best])
                        {
                            best = i;
                        }
                    }

                    confidence = Math.Min(confidence, probabilities[place * Alphabet.Length + best]);
                    characters.Add(Alphabet[best]);
                }

                return new LicensePlateReading
                {
                    LicensePlate = new String(characters.ToArray()).Replace("_", String.Empty),
                    Confidence = confidence,
                    Bounds = bounds,
                    IsAtEdge = !Rectangle.Inflate(new Rectangle(0, 0, picture.Width, picture.Height), -(int)(picture.Width * EdgeMargin), -(int)(picture.Height * EdgeMargin)).Contains(bounds)
                };
            }
        }

        /// <summary>A part of the picture scaled into the target rectangle of a grey picture of the given size: red, green and blue bytes, row by row.</summary>
        internal static byte[] GetPixels(Bitmap picture, Rectangle source, int width, int height, Rectangle target)
        {
            using (var scaled = new Bitmap(width, height, PixelFormat.Format24bppRgb))
            {
                using (var graphics = Graphics.FromImage(scaled))
                using (var attributes = new ImageAttributes())
                {
                    graphics.Clear(Color.FromArgb(114, 114, 114));
                    graphics.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    graphics.PixelOffsetMode = PixelOffsetMode.Half;
                    // Without this the edges would be mixed with transparent pixels.
                    attributes.SetWrapMode(WrapMode.TileFlipXY);
                    graphics.DrawImage(picture, target, source.X, source.Y, source.Width, source.Height, GraphicsUnit.Pixel, attributes);
                }

                var data = scaled.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
                try
                {
                    var result = new byte[width * height * 3];
                    var row = new byte[width * 3];
                    for (var y = 0; y < height; y++)
                    {
                        Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, row.Length);
                        for (var x = 0; x < row.Length; x += 3)
                        {
                            // The bitmap has the colors in the opposite order.
                            var pixel = y * row.Length + x;
                            result[pixel] = row[x + 2];
                            result[pixel + 1] = row[x + 1];
                            result[pixel + 2] = row[x];
                        }
                    }

                    return result;
                }
                finally
                {
                    scaled.UnlockBits(data);
                }
            }
        }

        private static byte[] GetModel(string name)
        {
            using (var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("LicensePlates/" + name))
            using (var model = new MemoryStream())
            {
                resource.CopyTo(model);
                return model.ToArray();
            }
        }
    }
}
