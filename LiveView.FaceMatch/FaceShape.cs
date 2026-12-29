using System;
using System.Collections.Generic;
using System.Linq;

namespace LiveView.FaceMatch
{
    /// <summary>The head's pose (degrees) and the face's proportions, from MediaPipe's 478 points.</summary>
    internal sealed class FaceShape
    {
        private static readonly (string Name, int[] Points)[] Spans =
        {
            ("face width", new[] { 234, 454 }), ("face height", new[] { 10, 152 }), ("nose length", new[] { 168, 2 }),
            ("nose width", new[] { 64, 294 }), ("mouth width", new[] { 61, 291 }), ("lower face", new[] { 2, 152 }),
            ("eye width", new[] { 33, 133, 362, 263 }), ("brow to eye", new[] { 105, 159, 334, 386 })
        };

        public double Yaw { get; set; }

        public double Pitch { get; set; }

        /// <summary>Each span as a share of the pupils' distance.</summary>
        public Dictionary<string, double> Ratios { get; set; }

        /// <param name="points">x, y, z of each point in the same unit.</param>
        public static Dictionary<string, double> RatiosOf(double[][] points)
        {
            double Distance(int a, int b) => Math.Sqrt(Enumerable.Range(0, 3).Sum(i => (points[a][i] - points[b][i]) * (points[a][i] - points[b][i])));
            var unit = Math.Max(Distance(468, 473), 1e-9);
            return Spans.ToDictionary(span => span.Name, span => Enumerable.Range(0, span.Points.Length / 2)
                .Average(pair => Distance(span.Points[2 * pair], span.Points[(2 * pair) + 1])) / unit);
        }

        /// <param name="matrix">The facial transformation matrix, column by column, 4 rows.</param>
        public static (double Yaw, double Pitch) Angles(float[] matrix)
        {
            double At(int row, int column) => matrix[(column * 4) + row];
            var yaw = Math.Asin(Math.Clamp(-At(2, 0), -1, 1));
            var pitch = Math.Atan2(At(2, 1), At(2, 2));
            return (yaw * 180 / Math.PI, pitch * 180 / Math.PI);
        }
    }
}
