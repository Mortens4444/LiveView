using System;

namespace LiveView.FaceMatch
{
    /// <summary>
    /// How likely two faces are the same person, from the likeness (cosine) of their numbers, by a logistic curve fitted on labelled pairs for each quality class
    /// (LFW's 6000 pairs; photos years apart: CALFW's 6000 pairs). It assumes that before looking the two were as likely the same person as not.
    /// </summary>
    internal static class Score
    {
        public const double GapYears = 10;

        private const double Floor = 1; // the percentage stays between Floor and 100 - Floor: no picture pair is certain

        /// <summary>The quality class by the smaller eyes' distance (pixels).</summary>
        public static string Quality(double eyes)
        {
            return eyes >= 35 ? "good" : eyes >= 18 ? "small" : "tiny";
        }

        /// <summary>Photos years apart have their own curve, when the faces are not tiny.</summary>
        public static bool IsCrossAge(string quality, double? yearsApart)
        {
            return yearsApart >= GapYears && quality != "tiny";
        }

        public static double Percent(double likeness, string quality = "good", double? yearsApart = null)
        {
            var (slope, middle) = IsCrossAge(quality, yearsApart) ? (17.4, 0.308)
                : quality == "good" ? (23.3, 0.339)
                : quality == "small" ? (23.3, 0.326)
                : (23.3, 0.280);
            var z = Math.Clamp(slope * (likeness - middle), -60, 60);
            return Math.Clamp(100 / (1 + Math.Exp(-z)), Floor, 100 - Floor);
        }

        public static string Band(double percent)
        {
            return percent >= 90 ? "The same person"
                : percent >= 60 ? "Probably the same person"
                : percent >= 40 ? "It cannot be decided"
                : percent >= 10 ? "Probably two different people"
                : "Two different people";
        }
    }
}
