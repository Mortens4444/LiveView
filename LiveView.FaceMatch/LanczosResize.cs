using System;

namespace LiveView.FaceMatch
{
    /// <summary>
    /// A square colour picture resized as Pillow's LANCZOS does it (OpenCV's Lanczos differs enough to move the face's points): the points are then those of the original program.
    /// </summary>
    internal static class LanczosResize
    {
        private const int Precision = 22;

        public static byte[] Square(byte[] pixels, int from, int to)
        {
            var (starts, weights) = Coefficients(from, to);
            var across = new byte[from * to * 3];
            for (var y = 0; y < from; y++)
            {
                for (var x = 0; x < to; x++)
                {
                    Mix(pixels, ((y * from) + starts[x]) * 3, 3, weights[x], across, ((y * to) + x) * 3);
                }
            }

            var result = new byte[to * to * 3];
            for (var y = 0; y < to; y++)
            {
                for (var x = 0; x < to; x++)
                {
                    Mix(across, ((starts[y] * to) + x) * 3, to * 3, weights[y], result, ((y * to) + x) * 3);
                }
            }

            return result;
        }

        private static void Mix(byte[] source, int first, int step, int[] weights, byte[] target, int at)
        {
            for (var channel = 0; channel < 3; channel++)
            {
                var sum = 1 << (Precision - 1);
                for (var i = 0; i < weights.Length; i++)
                {
                    sum += source[first + (i * step) + channel] * weights[i];
                }

                target[at + channel] = (byte)Math.Clamp(sum >> Precision, 0, 255);
            }
        }

        private static (int[] Starts, int[][] Weights) Coefficients(int from, int to)
        {
            var scale = (double)from / to;
            var stretch = Math.Max(scale, 1);
            var support = 3 * stretch;
            var starts = new int[to];
            var weights = new int[to][];
            for (var x = 0; x < to; x++)
            {
                var centre = (x + 0.5) * scale;
                var first = Math.Max((int)(centre - support + 0.5), 0);
                var last = Math.Min((int)(centre + support + 0.5), from);
                var values = new double[last - first];
                var total = 0.0;
                for (var i = 0; i < values.Length; i++)
                {
                    values[i] = Lanczos((i + first - centre + 0.5) / stretch);
                    total += values[i];
                }

                starts[x] = first;
                weights[x] = Array.ConvertAll(values, value => (int)Math.Round(value / total * (1 << Precision), MidpointRounding.AwayFromZero));
            }

            return (starts, weights);
        }

        private static double Lanczos(double x)
        {
            return x == 0 ? 1 : x <= -3 || x >= 3 ? 0 : 3 * Math.Sin(Math.PI * x) * Math.Sin(Math.PI * x / 3) / (Math.PI * Math.PI * x * x);
        }
    }
}
