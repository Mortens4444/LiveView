using System;
using System.Linq;
using System.Text.Json;

namespace LiveView.FaceMatch
{
    /// <summary>A rough guess of the age from the face's numbers (a softmax regression to FairFace's nine age bins).</summary>
    internal sealed class AgeGuess
    {
        private const double Spread = 0.8; // the share of the guess the range holds

        private static readonly double[] Middle = { 1, 6, 14.5, 24.5, 34.5, 44.5, 54.5, 64.5, 75 };
        private static readonly int[] Lows = { 0, 3, 10, 20, 30, 40, 50, 60, 70 };
        private static readonly int[] Highs = { 2, 9, 19, 29, 39, 49, 59, 69, 90 };

        public double Age { get; private set; }

        public int Low { get; private set; }

        public int High { get; private set; }

        private sealed class Model
        {
            public double[][] weights { get; set; }

            public double[] bias { get; set; }

            public double[] mean { get; set; }

            public double[] scale { get; set; }
        }

        private static readonly Lazy<Model> Loaded = new Lazy<Model>(() => JsonSerializer.Deserialize<Model>(FaceReader.Resource("age_model.json")));

        public static AgeGuess Guess(float[] feature)
        {
            var model = Loaded.Value;
            var x = feature.Select((value, i) => (value - model.mean[i]) / model.scale[i]).ToArray();

            var z = model.bias.Select((bias, bin) => bias + model.weights[bin].Zip(x, (w, v) => w * v).Sum()).ToArray();
            var max = z.Max();
            var exp = z.Select(value => Math.Exp(value - max)).ToArray();
            var total = exp.Sum();
            var shares = exp.Select(value => value / total).ToArray();

            var low = Array.IndexOf(shares, shares.Max());
            var high = low;
            var held = shares[low];
            while (held < Spread)
            {
                var left = low > 0 ? shares[low - 1] : -1;
                var right = high < shares.Length - 1 ? shares[high + 1] : -1;
                held += left >= right ? shares[--low] : shares[++high];
            }

            return new AgeGuess { Age = shares.Zip(Middle, (share, middle) => share * middle).Sum(), Low = Lows[low], High = Highs[high] };
        }
    }
}
