using LiveView.Dto;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace LiveView.Services.LicensePlates
{
    /// <summary>
    /// Decides which readings of a camera are real license plates: a plate counts when it was read the same way on more pictures.
    /// Every passing of a car is reported once: again only after the car has left the picture, not while it stands in it.
    /// </summary>
    public sealed class LicensePlateVotes
    {
        private const int MinReadings = 2;
        private const int MinLength = 5;
        private const float MinConfidence = 0.7f;

        /// <summary>So many characters may be read wrong (or be missing) on a plate that is still the same.</summary>
        private const int MaxWrongCharacters = 2;

        /// <summary>A car has left when its plate is missing from at least so many pictures, and for <see cref="MinAbsence"/>.</summary>
        private const int MinPicturesWithoutPlate = 3;

        private static readonly TimeSpan MinAbsence = TimeSpan.FromSeconds(2);

        private static readonly TimeSpan MaxTimeBetweenReadings = TimeSpan.FromSeconds(10);

        /// <summary>
        /// A plate that appears again where it was lost has not left (e.g. somebody has stopped in front of a parking car), unless another car was there meanwhile:
        /// it is reported again only when it was not seen for this long.
        /// </summary>
        public static readonly TimeSpan RepeatInSamePlaceAfter = TimeSpan.FromMinutes(5);

        private readonly Dictionary<string, Vote> votes = new Dictionary<string, Vote>();

        /// <summary>Returns the plates that became certain with this picture, with the picture on which they were read first: the cameras of a road section see a car at the same place then.</summary>
        /// <param name="readings">Every reading of the picture, the uncertain ones too: they show that a car is still there.</param>
        public IReadOnlyList<LicensePlateSighting> Add(IReadOnlyCollection<LicensePlateReading> readings, CameraPicture picture)
        {
            var now = picture.TimeUtc;
            foreach (var old in votes.Where(item => now - (item.Value.Reported ? item.Value.LastSeen : item.Value.LastRead) > (item.Value.Reported ? RepeatInSamePlaceAfter : MaxTimeBetweenReadings)).ToList())
            {
                votes.Remove(old.Key);
            }

            foreach (var (licensePlate, vote) in votes)
            {
                Follow(licensePlate, vote, readings, now);
            }

            var result = new List<LicensePlateSighting>();
            foreach (var reading in readings.Where(IsCertain))
            {
                if (!votes.TryGetValue(reading.LicensePlate, out var vote) || (vote.HasLeft && (vote.IsReplaced || !IsSamePlace(vote.Bounds, reading.Bounds))))
                {
                    votes[reading.LicensePlate] = vote = new Vote
                    {
                        FirstSighting = new LicensePlateSighting
                        {
                            LicensePlate = reading.LicensePlate,
                            Confidence = (int)Math.Round(reading.Confidence * 100),
                            Picture = picture.Content,
                            TimeUtc = now
                        }
                    };
                }

                vote.LastRead = now;
                vote.SeenAt(reading.Bounds, now);
                vote.Count++;
                if (vote.Count >= MinReadings && !vote.Reported)
                {
                    result.Add(vote.FirstSighting);
                    vote.FirstSighting = null;
                }
            }

            return result;
        }

        private static bool IsCertain(LicensePlateReading reading)
        {
            return reading.Confidence >= MinConfidence && reading.LicensePlate.Length >= MinLength && !reading.IsAtEdge;
        }

        /// <summary>Whether the car is still in the picture: its plate may be read wrong, or only a part of it is seen.</summary>
        private static void Follow(string licensePlate, Vote vote, IReadOnlyCollection<LicensePlateReading> readings, DateTime now)
        {
            var same = readings.FirstOrDefault(reading => IsSimilar(reading.LicensePlate, licensePlate));
            var inItsPlace = same == null ? readings.FirstOrDefault(reading => IsSamePlace(vote.Bounds, reading.Bounds)) : null;
            // Pictures without motion are not read: the time may have passed since the last picture.
            vote.HasLeft |= vote.PicturesWithoutPlate >= MinPicturesWithoutPlate && now - vote.LastSeen >= MinAbsence;
            vote.IsReplaced |= inItsPlace != null && IsCertain(inItsPlace);
            if (vote.HasLeft)
            {
                return;
            }

            if (same != null)
            {
                vote.SeenAt(same.Bounds, now);
            }
            else if (inItsPlace != null && !vote.IsReplaced)
            {
                vote.SeenAt(vote.Bounds, now);
            }
            else
            {
                vote.PicturesWithoutPlate++;
            }
        }

        /// <summary>At least the half of the smaller one is covered by the other one.</summary>
        private static bool IsSamePlace(Rectangle first, Rectangle second)
        {
            var common = Rectangle.Intersect(first, second);
            return !common.IsEmpty && 2L * common.Width * common.Height >= Math.Min((long)first.Width * first.Height, (long)second.Width * second.Height);
        }

        /// <summary>The number of the wrong, missing and additional characters (Levenshtein distance) is small.</summary>
        private static bool IsSimilar(string first, string second)
        {
            if (Math.Abs(first.Length - second.Length) > MaxWrongCharacters)
            {
                return false;
            }

            var previous = Enumerable.Range(0, second.Length + 1).ToArray();
            for (var i = 1; i <= first.Length; i++)
            {
                var current = new int[second.Length + 1];
                current[0] = i;
                for (var j = 1; j <= second.Length; j++)
                {
                    current[j] = Math.Min(Math.Min(previous[j], current[j - 1]) + 1, previous[j - 1] + (first[i - 1] == second[j - 1] ? 0 : 1));
                }

                previous = current;
            }

            return previous[second.Length] <= MaxWrongCharacters;
        }

        private sealed class Vote
        {
            public int Count { get; set; }

            /// <summary>When exactly this text was read.</summary>
            public DateTime LastRead { get; set; }

            /// <summary>When the car was in the picture.</summary>
            public DateTime LastSeen { get; private set; }

            /// <summary>The last place of the plate.</summary>
            public Rectangle Bounds { get; private set; }

            public int PicturesWithoutPlate { get; set; }

            public bool HasLeft { get; set; }

            /// <summary>Another car is or was in its place.</summary>
            public bool IsReplaced { get; set; }

            /// <summary>Null when it was reported.</summary>
            public LicensePlateSighting FirstSighting { get; set; }

            public bool Reported => FirstSighting == null;

            public void SeenAt(Rectangle bounds, DateTime time)
            {
                Bounds = bounds;
                LastSeen = time;
                PicturesWithoutPlate = 0;
                HasLeft = false;
                IsReplaced = false;
            }
        }
    }
}
