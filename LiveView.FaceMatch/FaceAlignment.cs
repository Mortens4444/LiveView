using OpenCvSharp;
using System;

namespace LiveView.FaceMatch
{
    /// <summary>
    /// Turns, scales and moves a face so its five points (eyes, nose, mouth corners) come to the places SFace learnt them at:
    /// what OpenCV's FaceRecognizerSF.alignCrop does, which OpenCvSharp does not have.
    /// </summary>
    internal static class FaceAlignment
    {
        public const int Side = 112;

        private static readonly Point2d[] Template =
        {
            new Point2d(38.2946, 51.6963), new Point2d(73.5318, 51.5014), new Point2d(56.0252, 71.7366),
            new Point2d(41.5493, 92.3655), new Point2d(70.7299, 92.2041)
        };

        /// <summary>The best similarity transform (least squares) from the points to the template: [a, -b, tx; b, a, ty].</summary>
        public static double[] Similarity(Point2d[] points)
        {
            double sx = 0, sy = 0, dx = 0, dy = 0;
            for (var i = 0; i < Template.Length; i++)
            {
                sx += points[i].X;
                sy += points[i].Y;
                dx += Template[i].X;
                dy += Template[i].Y;
            }

            sx /= Template.Length;
            sy /= Template.Length;
            dx /= Template.Length;
            dy /= Template.Length;

            double dot = 0, cross = 0, norm = 0;
            for (var i = 0; i < Template.Length; i++)
            {
                var (px, py) = (points[i].X - sx, points[i].Y - sy);
                var (qx, qy) = (Template[i].X - dx, Template[i].Y - dy);
                dot += (px * qx) + (py * qy);
                cross += (px * qy) - (py * qx);
                norm += (px * px) + (py * py);
            }

            var a = dot / Math.Max(norm, 1e-9);
            var b = cross / Math.Max(norm, 1e-9);
            return new[] { a, -b, dx - (a * sx) + (b * sy), b, a, dy - (b * sx) - (a * sy) };
        }

        public static Mat Crop(Mat picture, Point2d[] points)
        {
            var values = Similarity(points);
            using (var transform = new Mat(2, 3, MatType.CV_64FC1))
            {
                for (var i = 0; i < 6; i++)
                {
                    transform.Set(i / 3, i % 3, values[i]);
                }

                var result = new Mat();
                Cv2.WarpAffine(picture, result, transform, new Size(Side, Side), InterpolationFlags.Linear);
                return result;
            }
        }
    }
}
