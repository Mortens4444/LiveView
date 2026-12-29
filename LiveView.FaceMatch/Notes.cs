using LiveView.Core.Services.FaceMatch;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace LiveView.FaceMatch
{
    /// <summary>What the two pictures allow and what makes the percentage less sure.</summary>
    internal static class Notes
    {
        private const double Blur = 40, Dark = 55, Bright = 205, Flat = 25, Doubt = 0.8;
        private const double Gap = 10, BigGap = 25, Child = 16, GuessedGap = 15;

        public static List<FaceMatchNote> Make(string quality, FaceMeasures[] measures, int[] counts, int[] chosen, double?[] ages, int?[] years, AgeGuess[] guesses)
        {
            var result = new List<FaceMatchNote>();
            void Add(string text, params object[] values) => result.Add(new FaceMatchNote { Text = text, Values = values.Select(value => Convert.ToString(value, CultureInfo.CurrentCulture)).ToArray() });

            if (quality == "small")
            {
                Add("The smaller face is {0} px between the eyes: details are lost, the estimate is less sure", Math.Round(measures.Min(m => m.Eyes)));
            }
            else if (quality == "tiny")
            {
                Add("The smaller face is only {0} px between the eyes: the estimate is rough", Math.Round(measures.Min(m => m.Eyes)));
            }

            for (var i = 0; i < 2; i++)
            {
                var (who, m) = (i == 0 ? "A" : "B", measures[i]);
                if (m.Sharpness < Blur)
                {
                    Add("Picture {0}'s face is blurred", who);
                }

                if (m.Light < Dark)
                {
                    Add("Picture {0}'s face is dark", who);
                }

                if (m.Light > Bright)
                {
                    Add("Picture {0}'s face is overexposed", who);
                }

                if (m.Contrast < Flat)
                {
                    Add("Picture {0}'s face has little contrast", who);
                }

                if (m.Score < Doubt)
                {
                    Add("On picture {0} the detector is not sure it sees a real face (a drawing, a mask, a statue?)", who);
                }

                if (counts[i] > 1)
                {
                    Add("Picture {0} has {1} faces: face {2} was compared", who, counts[i], chosen[i] + 1);
                }
            }

            var given = YearsApart(ages, years);
            if (given >= Gap)
            {
                Add(given >= BigGap ? "The pictures are {0} years apart: faces change much in that time, the estimate is less sure" : "The pictures are {0} years apart", Math.Round(given.Value));
            }

            for (var i = 0; i < 2; i++)
            {
                if (ages[i] == null)
                {
                    Add("Picture {0}'s age is guessed from the face: about {1}-{2} years (a rough guess; type the age if it is known)", i == 0 ? "A" : "B", guesses[i].Low, guesses[i].High);
                }
            }

            if (given == null)
            {
                var guessed = Math.Abs((ages[1] ?? guesses[1].Age) - (ages[0] ?? guesses[0].Age));
                if (guessed >= GuessedGap)
                {
                    Add("By the guessed ages the pictures may be about {0} years apart: faces change in that time", Math.Round(guessed));
                }
            }

            for (var i = 0; i < 2; i++)
            {
                if ((ages[i] ?? guesses[i].High) < Child)
                {
                    Add("Picture {0} shows a child: faces change most in childhood, the estimate is outside what was measured", i == 0 ? "A" : "B");
                }
            }

            // (a guessed gap never changes the percentage)
            if (Score.IsCrossAge(quality, given))
            {
                Add("The percentage comes from photos years apart: there the same person is missed more often");
            }

            return result;
        }

        /// <summary>The head's turn, and how the two faces' proportions compare.</summary>
        public static List<FaceMatchNote> OfShapes(FaceShape[] shapes)
        {
            const double Turned = 25, Profile = 50, Nodded = 25, RatioOff = 0.08, Frontal = 20;
            var result = new List<FaceMatchNote>();
            void Add(string text, params object[] values) => result.Add(new FaceMatchNote { Text = text, Values = values.Select(value => Convert.ToString(value, CultureInfo.CurrentCulture)).ToArray() });

            for (var i = 0; i < 2; i++)
            {
                var who = i == 0 ? "A" : "B";
                var yaw = Math.Abs(shapes[i]?.Yaw ?? 0);
                var pitch = Math.Abs(shapes[i]?.Pitch ?? 0);
                if (yaw >= Profile)
                {
                    Add("On picture {0} the head is seen in profile ({1} degrees): the face match is made for faces seen from the front", who, Math.Round(yaw));
                }
                else if (yaw >= Turned)
                {
                    Add("On picture {0} the head is turned by {1} degrees", who, Math.Round(yaw));
                }

                if (pitch >= Nodded)
                {
                    Add("On picture {0} the head is tilted up or down by {1} degrees", who, Math.Round(pitch));
                }
            }

            if (shapes.Any(shape => shape == null || Math.Abs(shape.Yaw) >= Frontal))
            {
                Add("The proportions are not compared: a head is turned or a face's points were not found");
                return result;
            }

            var off = shapes[0].Ratios
                .Select(ratio => (ratio.Key, Share: Math.Abs(ratio.Value - shapes[1].Ratios[ratio.Key]) / Math.Max((ratio.Value + shapes[1].Ratios[ratio.Key]) / 2, 1e-9)))
                .Where(ratio => ratio.Share > RatioOff)
                .OrderByDescending(ratio => ratio.Share)
                .ToList();
            if (off.Count == 0)
            {
                Add("The face's proportions agree within {0}% (weak evidence: a lens, a smile or an open mouth change them)", Math.Round(100 * RatioOff));
            }

            foreach (var (name, share) in off)
            {
                Add("The {0} differs by {1}% (of the pupils' distance)", name, Math.Round(100 * share));
            }

            return result;
        }

        /// <summary>The years between the pictures from the ages on them, else from the years they were taken, else null.</summary>
        public static double? YearsApart(double?[] ages, int?[] years)
        {
            if (ages[0] != null && ages[1] != null)
            {
                return Math.Abs(ages[1].Value - ages[0].Value);
            }

            return years[0] != null && years[1] != null ? Math.Abs(years[1].Value - years[0].Value) : null;
        }
    }
}
