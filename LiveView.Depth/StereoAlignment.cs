using LiveView.Core.Services.Depth;
using OpenCvSharp;
using OpenCvSharp.Features2D;
using System;
using System.Linq;
using static LiveView.Depth.VectorMath;

namespace LiveView.Depth
{
    /// <summary>
    /// How two cameras stand beside each other, found out from what both of them see: no calibration board is needed, only the angles of view and the distance of the cameras.
    /// It tells how to turn the two pictures so that a point is in the same row on both; then the shift of the point tells its distance.
    /// </summary>
    internal sealed class StereoAlignment
    {
        /// <summary>The longer side of the picture of the first camera when the depth is calculated.</summary>
        private const int DepthSize = 640;

        /// <summary>A picture that is turned a lot would be endless at its edge.</summary>
        private const double MaxStretch = 1.3;
        private const int MaxFeatures = 4000;
        private const float MaxMatchRatio = 0.75f;
        private const int MinMatches = 25;

        /// <summary>In pixels, on the pictures of the cameras.</summary>
        private const double MaxMatchError = 1.5;

        /// <summary>In pixels, on the turned pictures.</summary>
        private const double MinShift = 2;

        /// <summary>The cosine of the angle between the line of the cameras and their direction, when one of them is in front of the other.</summary>
        private const double MaxForward = 0.8;

        /// <summary>The number of the shifts that are tried is a multiple of it.</summary>
        private const int ShiftStep = 16;

        private Size pictureSize;
        private Size secondPictureSize;
        private double angle;
        private double secondAngle;
        private double[,] rotation;
        private double[,] secondRotation;

        private StereoAlignment()
        {
        }

        /// <summary>The distance of the two cameras in metres.</summary>
        public double Distance { get; private set; }

        /// <summary>The size of the turned pictures.</summary>
        public Size Size { get; private set; }

        /// <summary>The focal length and the centre of the turned pictures, in pixels.</summary>
        public double FocalLength { get; private set; }

        public double CenterX { get; private set; }

        public double CenterY { get; private set; }

        /// <summary>The largest shift of a point between the two pictures.</summary>
        public int MaxShift { get; private set; }

        /// <summary>So many quarter turns (counterclockwise) bring the turned pictures upright: when the cameras are above each other, their pictures are turned on their side.</summary>
        public int QuarterTurns { get; private set; }

        /// <summary>How many points were found on both pictures.</summary>
        public int MatchCount { get; private set; }

        /// <summary>How far the rows of the same point are from each other on the turned pictures, in pixels. The half of the points are better.</summary>
        public double RowError { get; private set; }

        /// <param name="angle">Degrees, along the longer side.</param>
        public static double GetFocalLength(Size size, double angle)
        {
            return Math.Max(size.Width, size.Height) / 2.0 / Math.Tan(angle * Math.PI / 360);
        }

        public bool IsFor(Size picture, Size secondPicture, DepthRequest request)
        {
            return picture == pictureSize && secondPicture == secondPictureSize && request.Angle == angle && request.SecondAngle == secondAngle && request.Distance == Distance;
        }

        /// <exception cref="DepthException">The two cameras do not see the same things, or not from different places.</exception>
        public static StereoAlignment Find(Mat picture, Mat secondPicture, DepthRequest request)
        {
            var result = new StereoAlignment
            {
                pictureSize = picture.Size(),
                secondPictureSize = secondPicture.Size(),
                angle = request.Angle,
                secondAngle = request.SecondAngle,
                Distance = request.Distance
            };
            var (points, secondPoints) = FindMatches(picture, secondPicture, request);
            result.Turn(points, secondPoints);
            return result;
        }

        /// <summary>The picture of the first camera turned; it has more columns on its left, and it can be larger.</summary>
        public Mat Render(Mat picture, int padding, int scale)
        {
            return Render(picture, angle, rotation, padding, scale);
        }

        public Mat RenderSecond(Mat secondPicture, int padding)
        {
            return Render(secondPicture, secondAngle, secondRotation, padding, 1);
        }

        private Mat Render(Mat picture, double pictureAngle, double[,] pictureRotation, int padding, int scale)
        {
            using (var camera = CreateMatrix(GetFocalLength(picture.Size(), pictureAngle), picture.Width / 2.0, picture.Height / 2.0))
            using (var turned = CreateMatrix(FocalLength * scale, (CenterX + padding) * scale, CenterY * scale))
            using (var turn = Mat.FromArray(pictureRotation))
            using (var distortion = new Mat())
            using (var columns = new Mat())
            using (var rows = new Mat())
            {
                Cv2.InitUndistortRectifyMap(camera, distortion, turn, turned, new Size((Size.Width + padding) * scale, Size.Height * scale), MatType.CV_32FC1, columns, rows);
                var result = new Mat();
                Cv2.Remap(picture, result, columns, rows, InterpolationFlags.Linear);
                return result;
            }
        }

        private static Mat CreateMatrix(double focalLength, double centerX, double centerY)
        {
            return Mat.FromArray(new[,] { { focalLength, 0, centerX }, { 0, focalLength, centerY }, { 0, 0, 1 } });
        }

        /// <summary>The points that are on both pictures, as directions: how far they are from the axis of the camera at the distance of 1.</summary>
        private static (Point2d[] Points, Point2d[] SecondPoints) FindMatches(Mat picture, Mat secondPicture, DepthRequest request)
        {
            using (var detector = SIFT.Create(MaxFeatures))
            using (var descriptors = new Mat())
            using (var secondDescriptors = new Mat())
            using (var matcher = new BFMatcher())
            {
                var keyPoints = FindKeyPoints(detector, picture, descriptors);
                var secondKeyPoints = FindKeyPoints(detector, secondPicture, secondDescriptors);
                if (keyPoints.Length < MinMatches || secondKeyPoints.Length < MinMatches)
                {
                    throw CreateTooFewMatches();
                }

                var matches = matcher.KnnMatch(descriptors, secondDescriptors, 2)
                    .Where(pair => pair.Length == 2 && pair[0].Distance < MaxMatchRatio * pair[1].Distance)
                    .Select(pair => pair[0])
                    .GroupBy(match => match.TrainIdx)
                    .Select(group => group.MinBy(match => match.Distance))
                    .ToList();
                if (matches.Count < MinMatches)
                {
                    throw CreateTooFewMatches();
                }

                return (matches.Select(match => ToDirection(keyPoints[match.QueryIdx].Pt, picture.Size(), request.Angle)).ToArray(),
                    matches.Select(match => ToDirection(secondKeyPoints[match.TrainIdx].Pt, secondPicture.Size(), request.SecondAngle)).ToArray());
            }
        }

        private static KeyPoint[] FindKeyPoints(SIFT detector, Mat picture, Mat descriptors)
        {
            using (var grey = picture.CvtColor(ColorConversionCodes.BGR2GRAY))
            {
                detector.DetectAndCompute(grey, null, out var result, descriptors);
                return result;
            }
        }

        private static Point2d ToDirection(Point2f point, Size size, double angle)
        {
            var focalLength = GetFocalLength(size, angle);
            return new Point2d((point.X - size.Width / 2.0) / focalLength, (point.Y - size.Height / 2.0) / focalLength);
        }

        private static DepthException CreateTooFewMatches()
        {
            return new DepthException("The two cameras see too few common things. Turn them to the same place, and put them closer to each other.");
        }

        private void Turn(Point2d[] points, Point2d[] secondPoints)
        {
            var maxError = MaxMatchError * 2 / (GetFocalLength(pictureSize, angle) + GetFocalLength(secondPictureSize, secondAngle));
            var pose = CameraPose.Find(points, secondPoints, maxError);
            if (pose == null || pose.Matches.Count < MinMatches)
            {
                throw CreateTooFewMatches();
            }

            // The place of the second camera in the coordinates of the first one, and the common direction of the two: these are the new axes.
            var turnBack = Transpose(pose.Turn);
            var right = Normalize(Multiply(turnBack, pose.Shift.Select(value => -value).ToArray()));
            var forward = Normalize(Add(new double[] { 0, 0, 1 }, Multiply(turnBack, new double[] { 0, 0, 1 }), 1));
            var forwardness = Dot(right, forward);
            if (Math.Abs(forwardness) > MaxForward)
            {
                throw new DepthException("The two cameras have to be beside each other, not one in front of the other.");
            }

            forward = Normalize(Add(forward, right, -forwardness));
            var down = Cross(forward, right);
            rotation = new[,] { { right[0], right[1], right[2] }, { down[0], down[1], down[2] }, { forward[0], forward[1], forward[2] } };
            secondRotation = Multiply(rotation, turnBack);

            // The top of the picture of the first camera, on the turned picture.
            var up = Multiply(rotation, new double[] { 0, -1, 0 });
            QuarterTurns = ((int)Math.Round(Math.Atan2(up[0], -up[1]) / (Math.PI / 2)) + 4) % 4;
            SetSize();

            var turnedPoints = pose.Matches.Select(index => (First: Project(points[index], rotation), Second: Project(secondPoints[index], secondRotation))).ToList();
            var shifts = turnedPoints.Select(pair => pair.First.X - pair.Second.X).OrderBy(value => value).ToList();
            if (shifts[shifts.Count / 2] < MinShift)
            {
                throw new DepthException("The pictures of the two cameras are too similar: put the cameras farther from each other.");
            }

            var largest = shifts[(int)(shifts.Count * 0.98)] * 1.4 + ShiftStep;
            MaxShift = (int)Math.Ceiling(Math.Min(largest, Size.Width / 2.0) / ShiftStep) * ShiftStep;
            MatchCount = turnedPoints.Count;
            RowError = turnedPoints.Select(pair => Math.Abs(pair.First.Y - pair.Second.Y)).OrderBy(value => value).ElementAt(turnedPoints.Count / 2);
        }

        /// <summary>The turned pictures are as large as the picture of the first camera needs.</summary>
        private void SetSize()
        {
            var scale = (double)DepthSize / Math.Max(pictureSize.Width, pictureSize.Height);
            FocalLength = GetFocalLength(pictureSize, angle) * scale;
            var limit = DepthSize / 2.0 * MaxStretch;
            var corners = new[] { new Point2f(0, 0), new Point2f(pictureSize.Width, 0), new Point2f(0, pictureSize.Height), new Point2f(pictureSize.Width, pictureSize.Height) }
                .Select(corner => Project(ToDirection(corner, pictureSize, angle), rotation))
                .Select(corner => new Point2d(Math.Clamp(corner.X, -limit, limit), Math.Clamp(corner.Y, -limit, limit)))
                .ToList();
            CenterX = -corners.Min(corner => corner.X);
            CenterY = -corners.Min(corner => corner.Y);
            Size = new Size((int)Math.Ceiling(corners.Max(corner => corner.X) + CenterX), (int)Math.Ceiling(corners.Max(corner => corner.Y) + CenterY));
        }

        /// <summary>Where a direction is on the turned picture, from its centre.</summary>
        private Point2d Project(Point2d direction, double[,] turn)
        {
            var turned = Multiply(turn, new[] { direction.X, direction.Y, 1 });
            var depth = Math.Max(turned[2], 0.01);
            return new Point2d(turned[0] / depth * FocalLength, turned[1] / depth * FocalLength);
        }
    }
}
