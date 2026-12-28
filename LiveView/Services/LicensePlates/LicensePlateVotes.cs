using LiveView.Dto;
using System;
using System.Collections.Generic;
using System.Linq;

namespace LiveView.Services.LicensePlates
{
    /// <summary>
    /// Decides which readings of a camera are real license plates: a plate counts when it was read the same way on more pictures.
    /// A plate that stays in the picture is reported once.
    /// </summary>
    public sealed class LicensePlateVotes
    {
        private const int MinReadings = 2;
        private const int MinLength = 5;
        private const float MinConfidence = 0.7f;

        private static readonly TimeSpan MaxTimeBetweenReadings = TimeSpan.FromSeconds(10);

        /// <summary>A plate that was not seen for this long is reported again.</summary>
        public static readonly TimeSpan RepeatAfter = TimeSpan.FromMinutes(5);

        private readonly Dictionary<string, Vote> votes = new Dictionary<string, Vote>();

        /// <summary>Returns the plates that became certain with this picture, with the picture on which they were read first: the cameras of a road section see a car at the same place then.</summary>
        public IReadOnlyList<LicensePlateSighting> Add(IEnumerable<LicensePlateReading> readings, CameraPicture picture)
        {
            var now = picture.TimeUtc;
            foreach (var old in votes.Where(item => now - item.Value.LastSeen > (item.Value.Reported ? RepeatAfter : MaxTimeBetweenReadings)).ToList())
            {
                votes.Remove(old.Key);
            }

            var result = new List<LicensePlateSighting>();
            foreach (var reading in readings.Where(reading => reading.Confidence >= MinConfidence && reading.LicensePlate.Length >= MinLength))
            {
                if (!votes.TryGetValue(reading.LicensePlate, out var vote))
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

                vote.LastSeen = now;
                vote.Count++;
                if (vote.Count >= MinReadings && !vote.Reported)
                {
                    result.Add(vote.FirstSighting);
                    vote.FirstSighting = null;
                }
            }

            return result;
        }

        private sealed class Vote
        {
            public int Count { get; set; }

            public DateTime LastSeen { get; set; }

            /// <summary>Null when it was reported.</summary>
            public LicensePlateSighting FirstSighting { get; set; }

            public bool Reported => FirstSighting == null;
        }
    }
}
