using Database.Models;
using LiveView.Dto;
using System;
using System.Collections.Generic;
using System.Linq;

namespace LiveView.Services.LicensePlates
{
    /// <summary>
    /// Finds the cars that were faster between the two cameras of a road section than allowed. The plates are kept only for as long as such a car needs for the section,
    /// in the memory.
    /// </summary>
    public sealed class AverageSpeedMeter
    {
        /// <summary>km/h. No car is so fast: the plate was misread, or both cameras see the same place.</summary>
        private const double MaxSpeed = 400;

        private readonly List<LicensePlateSighting> sightings = new List<LicensePlateSighting>();

        /// <summary>Returns the sections the car was too fast on, with its previous sighting at their other end.</summary>
        public IReadOnlyList<(RoadSection Section, LicensePlateSighting First)> Add(LicensePlateSighting sighting, IReadOnlyCollection<RoadSection> sections)
        {
            var result = new List<(RoadSection, LicensePlateSighting)>();
            foreach (var section in sections.Where(section => section.FirstCameraId == sighting.CameraId || section.SecondCameraId == sighting.CameraId))
            {
                var otherCameraId = section.FirstCameraId == sighting.CameraId ? section.SecondCameraId : section.FirstCameraId;
                var first = sightings.Where(other => other.CameraId == otherCameraId && other.LicensePlate == sighting.LicensePlate && other.TimeUtc < sighting.TimeUtc)
                    .OrderBy(other => other.TimeUtc).LastOrDefault();
                if (first == null)
                {
                    continue;
                }

                var speed = SpeedViolation.GetAverageSpeed(section.DistanceInMeters, sighting.TimeUtc - first.TimeUtc);
                if (speed > section.SpeedLimit && speed <= MaxSpeed)
                {
                    result.Add((section, first));
                }
            }

            sightings.Add(sighting);
            sightings.RemoveAll(old => !sections.Any(section => (section.FirstCameraId == old.CameraId || section.SecondCameraId == old.CameraId)
                && sighting.TimeUtc - old.TimeUtc < GetAllowedTime(section)));
            return result;
        }

        private static TimeSpan GetAllowedTime(RoadSection section)
        {
            return TimeSpan.FromHours(section.DistanceInMeters / 1000.0 / Math.Max(1, section.SpeedLimit));
        }
    }
}
