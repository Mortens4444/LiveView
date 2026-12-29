using OpenCvSharp;
using System;
using System.Linq;

namespace LiveView.Depth.Tests
{
    /// <summary>A made-up room: a wall 3 m away, and a board 1.5 m away before it, with a random pattern on both. It can be photographed from anywhere.</summary>
    internal sealed class Scene : IDisposable
    {
        public const double WallDistance = 3;
        public const double BoardDistance = 1.5;

        /// <summary>The half of its width and height.</summary>
        public const double BoardSize = 0.3;
        private const double WallSize = 4;
        private const int PixelsPerMetre = 300;

        private readonly Mat wall = CreatePattern(WallSize, 1, 0.75);
        private readonly Mat board = CreatePattern(BoardSize, 2, 1);

        public void Dispose()
        {
            wall.Dispose();
            board.Dispose();
        }

        /// <param name="position">Where the camera is (right, down, forward), in metres.</param>
        /// <param name="turn">Degrees around the horizontal axis (down), the vertical axis (right) and the axis of the camera (clockwise).</param>
        public byte[] TakePicture(Size size, double angle, double[] position, double[] turn)
        {
            var focalLength = Math.Max(size.Width, size.Height) / 2.0 / Math.Tan(angle * Math.PI / 360);
            using (var cameraMatrix = Mat.FromArray(new[,] { { focalLength, 0, size.Width / 2.0 }, { 0, focalLength, size.Height / 2.0 }, { 0, 0, 1 } }))
            using (var pitch = Rotate(-turn[0], 0))
            using (var yaw = Rotate(turn[1], 1))
            using (var roll = Rotate(turn[2], 2))
            using (var toWorld = Multiply(yaw, pitch, roll))
            using (var toCamera = new Mat())
            using (var result = new Mat(size, MatType.CV_8UC3, Scalar.Black))
            {
                Cv2.Transpose(toWorld, toCamera);
                Draw(result, wall, WallSize, WallDistance, cameraMatrix, toCamera, position);
                Draw(result, board, BoardSize, BoardDistance, cameraMatrix, toCamera, position);
                Cv2.ImEncode(".png", result, out var content);
                return content;
            }
        }

        private static void Draw(Mat picture, Mat pattern, double halfSize, double distance, Mat cameraMatrix, Mat toCamera, double[] position)
        {
            // The pixels of the pattern on the plane of the given distance, then to the pixels of the camera.
            using (var toPlane = Mat.FromArray(new[,]
            {
                { 1.0 / PixelsPerMetre, 0, -halfSize - position[0] },
                { 0, 1.0 / PixelsPerMetre, -halfSize - position[1] },
                { 0, 0, distance - position[2] }
            }))
            using (var homography = Multiply(cameraMatrix, toCamera, toPlane))
            using (var drawn = new Mat())
            using (var white = new Mat(pattern.Size(), MatType.CV_8UC1, Scalar.White))
            using (var mask = new Mat())
            {
                Cv2.WarpPerspective(pattern, drawn, homography, picture.Size(), InterpolationFlags.Area);
                Cv2.WarpPerspective(white, mask, homography, picture.Size(), InterpolationFlags.Nearest);
                drawn.CopyTo(picture, mask);
            }
        }

        private static Mat Multiply(Mat first, Mat second, Mat third)
        {
            using (var nothing = new Mat())
            using (var product = new Mat())
            {
                var result = new Mat();
                Cv2.Gemm(first, second, 1, nothing, 0, product);
                Cv2.Gemm(product, third, 1, nothing, 0, result);
                return result;
            }
        }

        private static Mat Rotate(double degrees, int axis)
        {
            var vector = new double[3];
            vector[axis] = degrees * Math.PI / 180;
            Cv2.Rodrigues(vector, out var matrix, out _);
            return Mat.FromArray(matrix);
        }

        private static Mat CreatePattern(double halfSize, int seed, double brightness)
        {
            var random = new Random(seed);
            var length = (int)(2 * halfSize * PixelsPerMetre);
            var result = new Mat(length, length, MatType.CV_8UC3, Scalar.All(200 * brightness));
            var count = length * length / 250;
            foreach (var _ in Enumerable.Range(0, count))
            {
                var color = new Scalar(random.Next(256) * brightness, random.Next(256) * brightness, random.Next(256) * brightness);
                result.Circle(new Point(random.Next(length), random.Next(length)), random.Next(2, 14), color, -1, LineTypes.AntiAlias);
            }

            return result;
        }
    }
}
