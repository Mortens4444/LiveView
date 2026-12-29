using Mtf.Police.Database.Models;
using System;

namespace LiveView.Services
{
    /// <summary>A candidate of the search of a face among the wanted persons.</summary>
    public sealed class WantedMatch
    {
        // (likeness, share of strangers at least this alike), measured on LFW with SFace; the strangers of a wanted list are 0.045 more alike.
        private static readonly (double Likeness, double Share)[] Strangers =
            { (0.25, 3.9e-2), (0.30, 9.7e-3), (0.35, 1.8e-3), (0.40, 2.5e-4), (0.45, 3.1e-5), (0.50, 6.2e-6), (0.60, 1.6e-6) };

        public WantedMatch(WantedPerson person, double likeness, string strength)
        {
            Person = person;
            Likeness = likeness;
            StrengthName = strength;
        }

        public WantedPerson Person { get; }

        public double Likeness { get; }

        /// <summary>A text of the language file.</summary>
        public string StrengthName { get; }

        /// <summary>
        /// How alike is told by how many strangers on a list this long would be as alike: the percentage of a pair of pictures takes the two for as likely the same
        /// person as not, which is far off when one face is held against thousands.
        /// </summary>
        public static string Strength(double likeness, int people)
        {
            var expected = people * Share(likeness - 0.045);
            return likeness >= 0.5 && expected < 0.1 ? "Strong likeness"
                : likeness >= 0.4 && expected < 3 ? "Possible likeness"
                : "Weak likeness";
        }

        // Between the measured points the logarithm of the share is taken as linear, outside them the share of the nearest one.
        private static double Share(double likeness)
        {
            var i = 1;
            while (i < Strangers.Length - 1 && likeness > Strangers[i].Likeness)
            {
                i++;
            }

            var (low, high) = (Strangers[i - 1], Strangers[i]);
            var part = Math.Clamp((likeness - low.Likeness) / (high.Likeness - low.Likeness), 0, 1);
            return Math.Exp(Math.Log(low.Share) + (part * (Math.Log(high.Share) - Math.Log(low.Share))));
        }
    }
}
