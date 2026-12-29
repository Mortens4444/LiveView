using System;
using System.Linq;

namespace LiveView.Depth
{
    /// <summary>Vectors of 3 numbers, and matrices of 3 rows and 3 columns.</summary>
    internal static class VectorMath
    {
        public static double[,] Transpose(double[,] matrix)
        {
            var result = new double[3, 3];
            for (var row = 0; row < 3; row++)
            {
                for (var column = 0; column < 3; column++)
                {
                    result[row, column] = matrix[column, row];
                }
            }

            return result;
        }

        public static double[,] Multiply(double[,] left, double[,] right)
        {
            var result = new double[3, 3];
            for (var row = 0; row < 3; row++)
            {
                for (var column = 0; column < 3; column++)
                {
                    result[row, column] = left[row, 0] * right[0, column] + left[row, 1] * right[1, column] + left[row, 2] * right[2, column];
                }
            }

            return result;
        }

        public static double[] Multiply(double[,] matrix, double[] vector)
        {
            return Enumerable.Range(0, 3).Select(row => matrix[row, 0] * vector[0] + matrix[row, 1] * vector[1] + matrix[row, 2] * vector[2]).ToArray();
        }

        public static double[] Add(double[] left, double[] right, double factor)
        {
            return left.Zip(right, (a, b) => a + b * factor).ToArray();
        }

        public static double Dot(double[] left, double[] right)
        {
            return left.Zip(right, (a, b) => a * b).Sum();
        }

        public static double[] Cross(double[] left, double[] right)
        {
            return new[] { left[1] * right[2] - left[2] * right[1], left[2] * right[0] - left[0] * right[2], left[0] * right[1] - left[1] * right[0] };
        }

        public static double[] Normalize(double[] vector)
        {
            var length = Math.Sqrt(Dot(vector, vector));
            return vector.Select(value => value / length).ToArray();
        }
    }
}
