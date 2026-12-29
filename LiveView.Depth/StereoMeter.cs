using LiveView.Core.Services.Depth;
using OpenCvSharp;
using System;
using System.Linq;

namespace LiveView.Depth
{
    /// <summary>
    /// Measures the distances with two cameras. A plain wall has no points that could be found on both pictures, so the gaps are filled with the estimate of the model,
    /// after it was fitted to the measured points.
    /// </summary>
    internal static class StereoMeter
    {
        private const int PictureScale = 2;
        private const int BlockSize = 5;

        /// <summary>The matcher gives 16ths of a pixel.</summary>
        private const int ShiftScale = 16;

        /// <summary>The turned white picture is not completely white, its numbers are rounded.</summary>
        private const byte MinVisible = 250;

        /// <summary>The model is not used when it does not agree with the cameras.</summary>
        private const double MinCorrelation = 0.6;
        private const int FitRounds = 6;

        /// <summary>A point counts as measured when the result is so close to its measured closeness.</summary>
        private const float MaxDifference = 0.1f;

        /// <summary>The farthest point is so many times as far as the farthest measured ones.</summary>
        private const float MaxFarther = 3;

        /// <param name="measuredPart">The part (0-1) of the points that were found on both pictures.</param>
        public static DepthResult Measure(Mat picture, Mat secondPicture, StereoAlignment alignment, DepthEstimator estimator, out double measuredPart)
        {
            using (var white = new Mat(picture.Size(), MatType.CV_8UC1, Scalar.White))
            using (var turnedWhite = alignment.Render(white, 0, 1))
            using (var visible = Upright(turnedWhite, alignment))
            using (var shifts = MeasureShifts(picture, secondPicture, alignment))
            using (var uprightShifts = Upright(shifts, alignment))
            using (var turnedTexture = alignment.Render(picture, 0, PictureScale))
            using (var texture = Upright(turnedTexture, alignment))
            using (var estimate = estimator.Estimate(texture))
            using (var estimateOfPoints = estimate.Resize(uprightShifts.Size(), 0, 0, InterpolationFlags.Linear))
            {
                uprightShifts.GetArray(out float[] measured);
                visible.GetArray(out byte[] isVisible);
                estimateOfPoints.GetArray(out float[] estimated);
                for (var i = 0; i < measured.Length; i++)
                {
                    // The shift of a point is proportional to its closeness (1 / distance).
                    measured[i] = isVisible[i] >= MinVisible && measured[i] > 0 ? (float)(measured[i] / (alignment.FocalLength * alignment.Distance)) : 0;
                }

                measuredPart = (double)measured.Count(value => value > 0) / measured.Length;
                var closeness = Combine(measured, estimated, uprightShifts.Size());
                var depths = new float[closeness.Length];
                for (var i = 0; i < depths.Length; i++)
                {
                    if (isVisible[i] >= MinVisible && closeness[i] > 0)
                    {
                        var isMeasured = measured[i] > 0 && Math.Abs(closeness[i] / measured[i] - 1) < MaxDifference;
                        depths[i] = (isMeasured ? 1 : -1) / closeness[i];
                    }
                }

                var center = GetCenter(alignment);
                return new DepthResult
                {
                    Width = uprightShifts.Width,
                    Height = uprightShifts.Height,
                    FocalLength = alignment.FocalLength,
                    CenterX = center.X,
                    CenterY = center.Y,
                    IsMeasured = true,
                    Picture = DepthCalculator.Encode(texture),
                    Depths = DepthCalculator.ToBytes(depths)
                };
            }
        }

        /// <summary>How many pixels a point is farther on the left on the picture of the second camera; 0 or less where it was not found.</summary>
        private static Mat MeasureShifts(Mat picture, Mat secondPicture, StereoAlignment alignment)
        {
            // The matcher skips the first columns, the ones without a pair.
            var padding = alignment.MaxShift;
            using (var turned = alignment.Render(picture, padding, 1))
            using (var secondTurned = alignment.RenderSecond(secondPicture, padding))
            using (var matcher = StereoSGBM.Create(0, alignment.MaxShift, BlockSize, 8 * 3 * BlockSize * BlockSize, 32 * 3 * BlockSize * BlockSize, 1, 63, 10, 100, 2))
            using (var shifts = new Mat())
            {
                matcher.Compute(turned, secondTurned, shifts);
                using (var cropped = shifts[new Rect(padding, 0, alignment.Size.Width, alignment.Size.Height)])
                {
                    var result = new Mat();
                    cropped.ConvertTo(result, MatType.CV_32FC1, 1.0 / ShiftScale);
                    return result;
                }
            }
        }

        /// <summary>The closeness of every point: the estimate of the model changed to be equal to the measured closeness where that is known.</summary>
        private static float[] Combine(float[] measured, float[] estimated, Size size)
        {
            var known = Enumerable.Range(0, measured.Length).Where(index => measured[index] > 0).ToArray();
            if (known.Length == 0)
            {
                return measured;
            }

            var (factor, offset, correlation) = Fit(measured, estimated, known);
            if (factor <= 0 || correlation < MinCorrelation)
            {
                return measured;
            }

            var farthest = known.Select(index => measured[index]).OrderBy(value => value).ElementAt(known.Length / 50) / MaxFarther;
            var result = estimated.Select(value => Math.Max((float)(factor * value + offset), farthest)).ToArray();

            // The model is a little wrong everywhere, differently at every place: the measured points nearby tell how much.
            var corrections = new float[result.Length];
            var weights = new float[result.Length];
            foreach (var index in known)
            {
                var correction = (float)Math.Log(measured[index] / result[index]);
                if (Math.Abs(correction) < 0.7f)
                {
                    corrections[index] = correction;
                    weights[index] = 1;
                }
            }

            Blur(corrections, size);
            Blur(weights, size);
            for (var i = 0; i < result.Length; i++)
            {
                result[i] *= (float)Math.Exp(corrections[i] / (weights[i] + 0.05f));
            }

            return result;
        }

        /// <summary>The line that most points are close to: measured = factor * estimated + offset. The wrong ones are left out step by step.</summary>
        private static (double Factor, double Offset, double Correlation) Fit(float[] measured, float[] estimated, int[] known)
        {
            double factor = 0, offset = 0, correlation = 0;
            var used = known;
            for (var round = 0; round < FitRounds; round++)
            {
                double sumX = 0, sumY = 0, sumXX = 0, sumXY = 0, sumYY = 0;
                foreach (var index in used)
                {
                    double x = estimated[index], y = measured[index];
                    sumX += x;
                    sumY += y;
                    sumXX += x * x;
                    sumXY += x * y;
                    sumYY += y * y;
                }

                var count = used.Length;
                var deviationX = count * sumXX - sumX * sumX;
                var deviationY = count * sumYY - sumY * sumY;
                if (count < 3 || deviationX <= 0 || deviationY <= 0)
                {
                    return (0, 0, 0);
                }

                factor = (count * sumXY - sumX * sumY) / deviationX;
                offset = (sumY - factor * sumX) / count;
                correlation = (count * sumXY - sumX * sumY) / Math.Sqrt(deviationX * deviationY);

                var errors = known.Select(index => Math.Abs(factor * estimated[index] + offset - measured[index])).ToArray();
                var limit = errors.OrderBy(error => error).ElementAt(errors.Length / 2) * 2.5;
                used = known.Where((index, position) => errors[position] <= limit).ToArray();
            }

            return (factor, offset, correlation);
        }

        private static void Blur(float[] values, Size size)
        {
            using (var map = new Mat(size, MatType.CV_32FC1))
            {
                map.SetArray(values);
                using (var blurred = map.GaussianBlur(new Size(), size.Width / 40.0))
                {
                    blurred.GetArray(out float[] result);
                    result.CopyTo(values, 0);
                }
            }
        }

        private static Mat Upright(Mat turned, StereoAlignment alignment)
        {
            var result = new Mat();
            switch (alignment.QuarterTurns)
            {
                case 1:
                    Cv2.Rotate(turned, result, RotateFlags.Rotate90Counterclockwise);
                    break;
                case 2:
                    Cv2.Rotate(turned, result, RotateFlags.Rotate180);
                    break;
                case 3:
                    Cv2.Rotate(turned, result, RotateFlags.Rotate90Clockwise);
                    break;
                default:
                    turned.CopyTo(result);
                    break;
            }

            return result;
        }

        private static Point2d GetCenter(StereoAlignment alignment)
        {
            switch (alignment.QuarterTurns)
            {
                case 1:
                    return new Point2d(alignment.CenterY, alignment.Size.Width - alignment.CenterX);
                case 2:
                    return new Point2d(alignment.Size.Width - alignment.CenterX, alignment.Size.Height - alignment.CenterY);
                case 3:
                    return new Point2d(alignment.Size.Height - alignment.CenterY, alignment.CenterX);
                default:
                    return new Point2d(alignment.CenterX, alignment.CenterY);
            }
        }
    }
}
