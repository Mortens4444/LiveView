using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace LiveView.Dto
{
    /// <summary>
    /// What the "3D picture" window remembers of the cameras: how wide they see, and how far they are from each other. Its text is stored in the general options, e.g. "5,12;5=69;12=60.5;5-12=10".
    /// </summary>
    public sealed class DepthCameraSettings
    {
        /// <summary>Degrees: the camera of most phones.</summary>
        public const double DefaultAngle = 69;

        /// <summary>Centimetres.</summary>
        public const double DefaultDistance = 10;

        /// <summary>The size of the column in the database.</summary>
        private const int MaxLength = 256;

        /// <summary>The angles by the id of the camera, and the distances by the ids of the two cameras (the smaller one first); the latest ones are at the end.</summary>
        private readonly List<KeyValuePair<string, double>> values = new List<KeyValuePair<string, double>>();

        /// <summary>The selected cameras, 0 when there is none.</summary>
        public int CameraId { get; set; }

        public int SecondCameraId { get; set; }

        /// <summary>What cannot be read is left out.</summary>
        public static DepthCameraSettings Parse(string text)
        {
            var result = new DepthCameraSettings();
            var parts = (text ?? String.Empty).Split(';');
            var cameras = parts[0].Split(',');
            if (cameras.Length == 2 && Int32.TryParse(cameras[0], out var cameraId) && Int32.TryParse(cameras[1], out var secondCameraId))
            {
                result.CameraId = cameraId;
                result.SecondCameraId = secondCameraId;
            }

            foreach (var pair in parts.Skip(1).Select(part => part.Split('=')))
            {
                if (pair.Length == 2 && Double.TryParse(pair[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                {
                    result.Set(pair[0], value);
                }
            }

            return result;
        }

        /// <summary>The oldest values are forgotten when there are too many.</summary>
        public override string ToString()
        {
            var result = $"{CameraId},{SecondCameraId}";
            var kept = values.Select(pair => String.Create(CultureInfo.InvariantCulture, $";{pair.Key}={pair.Value:0.##}")).Reverse().ToList();
            var length = result.Length;
            return result + String.Concat(kept.TakeWhile(value => (length += value.Length) <= MaxLength).Reverse());
        }

        public double GetAngle(int cameraId)
        {
            return Get(GetKey(cameraId), DefaultAngle);
        }

        public void SetAngle(int cameraId, double angle)
        {
            Set(GetKey(cameraId), angle);
        }

        public double GetDistance(int cameraId, int secondCameraId)
        {
            return Get(GetKey(cameraId, secondCameraId), DefaultDistance);
        }

        public void SetDistance(int cameraId, int secondCameraId, double distance)
        {
            Set(GetKey(cameraId, secondCameraId), distance);
        }

        private static string GetKey(int cameraId)
        {
            return cameraId.ToString(CultureInfo.InvariantCulture);
        }

        private static string GetKey(int cameraId, int secondCameraId)
        {
            return $"{Math.Min(cameraId, secondCameraId)}-{Math.Max(cameraId, secondCameraId)}";
        }

        private double Get(string key, double defaultValue)
        {
            var index = values.FindIndex(pair => pair.Key == key);
            return index < 0 ? defaultValue : values[index].Value;
        }

        private void Set(string key, double value)
        {
            values.RemoveAll(pair => pair.Key == key);
            values.Add(new KeyValuePair<string, double>(key, value));
        }
    }
}
