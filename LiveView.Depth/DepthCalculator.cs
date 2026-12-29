using LiveView.Core.Services.Depth;
using OpenCvSharp;
using System;
using System.Runtime.InteropServices;

namespace LiveView.Depth
{
    /// <summary>Estimates the depth of one picture, or measures it on the pictures of two cameras.</summary>
    internal sealed class DepthCalculator : IDisposable
    {
        private const int Threads = 4;

        /// <summary>The longer side of the picture that is shown on the 3D surface.</summary>
        private const int MaxPictureSize = 1280;
        private const int JpegQuality = 90;

        /// <summary>
        /// A model only tells the order of the distances. The things are shown about so many times as deep as wide: otherwise everything would be stretched on the picture of a camera
        /// that sees narrowly.
        /// </summary>
        private const double EstimatedDeepness = 2.2;

        /// <summary>Points of the depth map, and a part of its range: smaller differences than this are smoothed.</summary>
        private const int SmoothedDistance = 11;
        private const double SmoothedStep = 0.05;
        private const double MinMeasuredPart = 0.05;

        /// <summary>When the measured part decreases to this part of the original one, then somebody has moved a camera.</summary>
        private const double MinKeptPart = 0.6;

        private readonly DepthEstimator estimator = new DepthEstimator(Threads);
        private StereoAlignment alignment;

        /// <summary>The measured part of the picture just after the alignment.</summary>
        private double alignedPart;

        public DepthCalculator()
        {
            Cv2.SetNumThreads(Threads);
        }

        public void Dispose()
        {
            estimator.Dispose();
        }

        public DepthResult Calculate(DepthRequest request)
        {
            try
            {
                using (var picture = Decode(request.Picture))
                {
                    if (request.SecondPicture == null)
                    {
                        return Estimate(picture, request.Angle);
                    }

                    using (var secondPicture = Decode(request.SecondPicture))
                    {
                        return Measure(picture, secondPicture, request);
                    }
                }
            }
            catch (DepthException exception)
            {
                return new DepthResult { Error = exception.Message };
            }
            catch (OpenCVException exception)
            {
                Console.Error.WriteLine(exception);
                return new DepthResult { Error = "The depth of the picture cannot be calculated." };
            }
        }

        private static Mat Decode(byte[] picture)
        {
            var result = Cv2.ImDecode(picture, ImreadModes.Color);
            if (result.Empty())
            {
                result.Dispose();
                throw new DepthException("The picture cannot be read.");
            }

            var scale = (double)MaxPictureSize / Math.Max(result.Width, result.Height);
            if (scale >= 1)
            {
                return result;
            }

            using (result)
            {
                return result.Resize(new Size(), scale, scale, InterpolationFlags.Area);
            }
        }

        private DepthResult Estimate(Mat picture, double angle)
        {
            using (var estimated = estimator.Estimate(picture))
            using (var closeness = Smooth(estimated))
            {
                Cv2.MinMaxLoc(closeness, out double min, out double max);
                closeness.GetArray(out float[] values);
                var range = Math.Max(max - min, 1e-6);

                // The farthest point is so many times as far as the nearest one.
                var farthest = (float)(1 + EstimatedDeepness * 2 * Math.Tan(angle / 2 * Math.PI / 180));
                for (var i = 0; i < values.Length; i++)
                {
                    // Relative closeness (1 / distance): from 1 / farthest to 1.
                    values[i] = farthest / (1 + (farthest - 1) * (float)((values[i] - min) / range));
                }

                return new DepthResult
                {
                    Width = closeness.Width,
                    Height = closeness.Height,
                    FocalLength = StereoAlignment.GetFocalLength(closeness.Size(), angle),
                    CenterX = closeness.Width / 2.0,
                    CenterY = closeness.Height / 2.0,
                    Picture = Encode(picture),
                    Depths = ToBytes(values)
                };
            }
        }

        /// <summary>The numbers of the small model are a little rough, and that is well visible on a far wall. The edges of the things stay sharp.</summary>
        private static Mat Smooth(Mat closeness)
        {
            Cv2.MinMaxLoc(closeness, out double min, out double max);
            using (var median = closeness.MedianBlur(5))
            {
                return median.BilateralFilter(SmoothedDistance, SmoothedStep * Math.Max(max - min, 1e-6), SmoothedDistance / 3.0);
            }
        }

        private DepthResult Measure(Mat picture, Mat secondPicture, DepthRequest request)
        {
            if (!request.Align && alignment?.IsFor(picture.Size(), secondPicture.Size(), request) == true)
            {
                var result = StereoMeter.Measure(picture, secondPicture, alignment, estimator, out var measuredPart);
                if (measuredPart >= alignedPart * MinKeptPart)
                {
                    return result;
                }
            }

            alignment = null;
            var newAlignment = StereoAlignment.Find(picture, secondPicture, request);
            var newResult = StereoMeter.Measure(picture, secondPicture, newAlignment, estimator, out alignedPart);
            if (alignedPart < MinMeasuredPart)
            {
                throw new DepthException("The distances cannot be measured on these pictures: the two cameras have to see the same things, in good light.");
            }

            alignment = newAlignment;
            return newResult;
        }

        internal static byte[] Encode(Mat picture)
        {
            Cv2.ImEncode(".jpg", picture, out var result, new ImageEncodingParam(ImwriteFlags.JpegQuality, JpegQuality));
            return result;
        }

        internal static byte[] ToBytes(float[] values)
        {
            return MemoryMarshal.AsBytes(values.AsSpan()).ToArray();
        }
    }
}
