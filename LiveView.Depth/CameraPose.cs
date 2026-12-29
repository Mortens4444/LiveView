using OpenCvSharp;
using System;
using System.Collections.Generic;
using System.Linq;
using static LiveView.Depth.VectorMath;

namespace LiveView.Depth
{
    /// <summary>How the second camera is turned and where it is, seen from the first one: a point is at Turn * point + Shift for the second camera.</summary>
    internal sealed class CameraPose
    {
        private const double Confidence = 0.9999;
        private const int Rounds = 15;

        /// <summary>The turn (3) and the direction of the shift (2).</summary>
        private const int UnknownCount = 5;
        private const double SmallStep = 1e-6;

        private CameraPose(double[,] turn, double[] shift)
        {
            Turn = turn;
            Shift = shift;
        }

        public double[,] Turn { get; }

        /// <summary>Its length is 1: the pictures do not tell the real distance.</summary>
        public double[] Shift { get; }

        /// <summary>The matches that agree with it.</summary>
        public IReadOnlyList<int> Matches { get; private set; }

        /// <param name="points">Directions: how far the points are from the axis of the camera at the distance of 1.</param>
        /// <param name="maxError">In the same unit.</param>
        /// <returns>Null when there is none that enough points agree with.</returns>
        public static CameraPose Find(Point2d[] points, Point2d[] secondPoints, double maxError)
        {
            using (var identity = Mat.FromArray(new double[,] { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } }))
            using (var mask = new Mat())
            using (var turn = new Mat())
            using (var shift = new Mat())
            using (var essential = Cv2.FindEssentialMat(InputArray.Create(points), InputArray.Create(secondPoints), identity, EssentialMatMethod.Ransac, Confidence, maxError, mask))
            {
                if (essential.Rows != 3 || essential.Cols != 3)
                {
                    return null;
                }

                // Every distance is good: the cameras may be close to each other.
                Cv2.RecoverPose(essential, InputArray.Create(points), InputArray.Create(secondPoints), identity, turn, shift, double.MaxValue, mask);
                turn.GetRectangularArray(out double[,] turnValues);
                shift.GetArray(out double[] shiftValues);
                mask.GetArray(out byte[] isMatch);
                var matches = Enumerable.Range(0, points.Length).Where(index => isMatch[index] != 0).ToArray();
                var result = matches.Length < UnknownCount ? new CameraPose(turnValues, shiftValues) : Refine(new CameraPose(turnValues, shiftValues), points, secondPoints, matches, maxError);
                var errors = result.GetErrors(points, secondPoints, matches);
                result.Matches = matches.Where((index, position) => Math.Abs(errors[position]) < maxError).ToArray();
                return result;
            }
        }

        /// <summary>
        /// The found pose comes from the best 5 points, it is about 2 degrees wrong. Here it is changed step by step (Gauss-Newton) until it is the best one for all of them:
        /// the rows of the turned pictures have to be the same within half a pixel.
        /// </summary>
        private static CameraPose Refine(CameraPose pose, Point2d[] points, Point2d[] secondPoints, int[] matches, double maxError)
        {
            for (var round = 0; round < Rounds; round++)
            {
                var errors = pose.GetErrors(points, secondPoints, matches);
                var slopes = Enumerable.Range(0, UnknownCount)
                    .Select(unknown => pose.Change(Enumerable.Range(0, UnknownCount).Select(index => index == unknown ? SmallStep : 0).ToArray()).GetErrors(points, secondPoints, matches))
                    .Select(changed => changed.Zip(errors, (after, before) => (after - before) / SmallStep).ToArray())
                    .ToArray();

                // The farther a point is from its place, the less it counts.
                var weights = errors.Select(error => 1 / (1 + 9 * error * error / (maxError * maxError))).ToArray();
                var left = new double[UnknownCount, UnknownCount];
                var right = new double[UnknownCount];
                for (var row = 0; row < UnknownCount; row++)
                {
                    for (var column = 0; column < UnknownCount; column++)
                    {
                        left[row, column] = Enumerable.Range(0, matches.Length).Sum(index => weights[index] * slopes[row][index] * slopes[column][index]);
                    }

                    left[row, row] *= 1 + 1e-6;
                    right[row] = -Enumerable.Range(0, matches.Length).Sum(index => weights[index] * slopes[row][index] * errors[index]);
                }

                using (var leftSide = Mat.FromArray(left))
                using (var rightSide = Mat.FromPixelData(UnknownCount, 1, MatType.CV_64FC1, right))
                using (var solution = new Mat())
                {
                    if (!Cv2.Solve(leftSide, rightSide, solution, DecompTypes.SVD))
                    {
                        return pose;
                    }

                    solution.GetArray(out double[] change);
                    pose = pose.Change(change);
                    if (change.All(value => Math.Abs(value) < SmallStep))
                    {
                        return pose;
                    }
                }
            }

            return pose;
        }

        private CameraPose Change(double[] change)
        {
            Cv2.Rodrigues(change.Take(3).ToArray(), out var turn, out _);

            // Two directions that are perpendicular to the shift.
            var side = Normalize(Cross(Shift, Math.Abs(Shift[0]) < 0.8 ? new double[] { 1, 0, 0 } : new double[] { 0, 1, 0 }));
            return new CameraPose(Multiply(turn, Turn), Normalize(Add(Add(Shift, side, change[3]), Cross(Shift, side), change[4])));
        }

        /// <summary>How far the points are from the line on which the other picture says they are (Sampson distance).</summary>
        private double[] GetErrors(Point2d[] points, Point2d[] secondPoints, int[] matches)
        {
            var essential = Multiply(new[,] { { 0, -Shift[2], Shift[1] }, { Shift[2], 0, -Shift[0] }, { -Shift[1], Shift[0], 0 } }, Turn);
            return matches.Select(index =>
            {
                var (first, second) = (points[index], secondPoints[index]);
                var lineX = essential[0, 0] * first.X + essential[0, 1] * first.Y + essential[0, 2];
                var lineY = essential[1, 0] * first.X + essential[1, 1] * first.Y + essential[1, 2];
                var lineZ = essential[2, 0] * first.X + essential[2, 1] * first.Y + essential[2, 2];
                var secondLineX = essential[0, 0] * second.X + essential[1, 0] * second.Y + essential[2, 0];
                var secondLineY = essential[0, 1] * second.X + essential[1, 1] * second.Y + essential[2, 1];
                return (second.X * lineX + second.Y * lineY + lineZ) / Math.Sqrt(lineX * lineX + lineY * lineY + secondLineX * secondLineX + secondLineY * secondLineY + 1e-20);
            }).ToArray();
        }
    }
}
