using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace LiveView.Recording
{
    /// <summary>
    /// Changes a camera in the text of the settings file (recorder.json). The file is written by people: their comments, the order and the format of the rest stay.
    /// </summary>
    public static class RecorderSettingsEditor
    {
        private const string CameraIndent = "    ";

        /// <summary>Sets the switches of the camera (and its stream with the login when it is told), or adds the camera when it is not in the file. Returns the new text.</summary>
        /// <exception cref="InvalidDataException">The text is not valid, or the camera has no stream that can be recorded.</exception>
        public static string SetCamera(string json, int id, RecorderCameraSettings settings)
        {
            // It has to be valid before too: an error of the file is not the fault of the change.
            var isKnown = RecorderSettings.Parse(json).Cameras.Any(camera => camera.Id == id);
            if ((!isKnown || settings.Url != null) && !CameraStreamReader.CanRead(settings.Url))
            {
                throw new InvalidDataException("The recorder can only record a camera with an HTTP(S) MJPEG or an RTSP stream.");
            }

            var text = Encoding.UTF8.GetBytes(json);
            var places = FindPlaces(text, id);
            var newLine = json.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
            var edits = isKnown ? GetCameraEdits(text, places, settings) : new List<Edit> { GetNewCameraEdit(places, id, settings, newLine) };
            foreach (var edit in edits.OrderByDescending(edit => edit.Start))
            {
                text = text.Take(edit.Start).Concat(Encoding.UTF8.GetBytes(edit.Text)).Concat(text.Skip(edit.Start + edit.Length)).ToArray();
            }

            var result = Encoding.UTF8.GetString(text);
            var changed = RecorderSettings.Parse(result).Cameras.SingleOrDefault(camera => camera.Id == id);
            if (changed == null || changed.Record != settings.Record || changed.Continuous != settings.Continuous || changed.Sound != settings.Sound
                || (settings.Url != null && (changed.Url != settings.Url || (changed.UserName ?? String.Empty) != (settings.UserName ?? String.Empty) || (changed.Password ?? String.Empty) != (settings.Password ?? String.Empty))))
            {
                throw new InvalidDataException("The settings file cannot be changed automatically, edit it by hand.");
            }

            return result;
        }

        private static List<Edit> GetCameraEdits(byte[] text, Places places, RecorderCameraSettings settings)
        {
            var result = new List<Edit>();
            var missing = new StringBuilder();
            var defaults = new RecorderCamera();
            var values = new List<(string Name, object Value, object DefaultValue)>
            {
                (nameof(settings.Record), settings.Record, defaults.Record), (nameof(settings.Continuous), settings.Continuous, defaults.Continuous), (nameof(settings.Sound), settings.Sound, defaults.Sound)
            };
            if (settings.Url != null)
            {
                values.Add((nameof(settings.Url), settings.Url, defaults.Url));
                values.Add((nameof(settings.UserName), settings.UserName, defaults.UserName));
                values.Add((nameof(settings.Password), settings.Password, defaults.Password));
            }

            foreach (var (name, value, defaultValue) in values)
            {
                var newValue = JsonSerializer.Serialize(value, RecorderSettings.JsonOptions);
                if (places.Properties.TryGetValue(name, out var place))
                {
                    result.Add(new Edit(place.ValueStart, place.End - place.ValueStart, newValue));
                }
                else if (!Equals(value, defaultValue))
                {
                    missing.Append(',').Append(GetSeparator(text, places.Properties["Id"].NameStart)).Append($"\"{name}\": {newValue}");
                }
            }

            // After the id, that is always there.
            result.Add(new Edit(places.Properties["Id"].End, 0, missing.ToString()));
            return result;
        }

        /// <summary>The line break and the indentation before the property; a space when it is not the first thing in its line.</summary>
        private static string GetSeparator(byte[] text, int propertyStart)
        {
            var start = propertyStart;
            while (start > 0 && (text[start - 1] == ' ' || text[start - 1] == '\t'))
            {
                start--;
            }

            if (start == 0 || text[start - 1] != '\n')
            {
                return " ";
            }

            start -= start > 1 && text[start - 2] == '\r' ? 2 : 1;
            return Encoding.UTF8.GetString(text, start, propertyStart - start);
        }

        private static Edit GetNewCameraEdit(Places places, int id, RecorderCameraSettings settings, string newLine)
        {
            var camera = JsonSerializer.Serialize(new RecorderCamera
            {
                Id = id,
                Name = settings.Name,
                Url = settings.Url,
                UserName = settings.UserName,
                Password = settings.Password,
                Record = settings.Record,
                Continuous = settings.Continuous,
                Sound = settings.Sound
            }, RecorderSettings.JsonOptions);
            camera = String.Join(newLine, camera.Split('\n').Select(line => CameraIndent + line.TrimEnd('\r')));
            if (places.LastCameraEnd.HasValue)
            {
                return new Edit(places.LastCameraEnd.Value, 0, $",{newLine}{camera}");
            }

            camera = $"[{newLine}{camera}{newLine}  ]";
            return places.Cameras.HasValue
                ? new Edit(places.Cameras.Value.Start, places.Cameras.Value.Length, camera)
                // A comma at the end is allowed.
                : new Edit(places.RootStart, 0, $"{newLine}  \"Cameras\": {camera},");
        }

        /// <summary>Finds the camera list and the properties of the camera. The text is valid.</summary>
        private static Places FindPlaces(byte[] text, int id)
        {
            var result = new Places();
            var reader = new Utf8JsonReader(text, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            _ = reader.Read();
            result.RootStart = (int)reader.BytesConsumed;
            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                var isCameras = String.Equals(reader.GetString(), "Cameras", StringComparison.OrdinalIgnoreCase);
                _ = reader.Read();
                if (!isCameras)
                {
                    reader.Skip();
                    continue;
                }

                var start = (int)reader.TokenStartIndex;
                if (reader.TokenType == JsonTokenType.StartArray)
                {
                    ReadCameras(ref reader, id, result);
                }

                result.Cameras = (start, (int)reader.BytesConsumed - start);
            }

            return result;
        }

        private static void ReadCameras(ref Utf8JsonReader reader, int id, Places result)
        {
            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            {
                if (reader.TokenType == JsonTokenType.StartObject)
                {
                    var properties = new Dictionary<string, Property>(StringComparer.OrdinalIgnoreCase);
                    var cameraId = 0;
                    while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
                    {
                        var name = reader.GetString();
                        var nameStart = (int)reader.TokenStartIndex;
                        _ = reader.Read();
                        var valueStart = (int)reader.TokenStartIndex;
                        if (String.Equals(name, "Id", StringComparison.OrdinalIgnoreCase))
                        {
                            cameraId = reader.GetInt32();
                        }

                        reader.Skip();
                        properties[name] = new Property(nameStart, valueStart, (int)reader.BytesConsumed);
                    }

                    if (cameraId == id && properties.ContainsKey("Id"))
                    {
                        result.Properties = properties;
                    }
                }

                result.LastCameraEnd = (int)reader.BytesConsumed;
            }
        }

        /// <summary>Positions in the UTF-8 text.</summary>
        private sealed class Places
        {
            /// <summary>After the first brace.</summary>
            public int RootStart { get; set; }

            /// <summary>The value of the "Cameras" property; null when there is no such property.</summary>
            public (int Start, int Length)? Cameras { get; set; }

            public int? LastCameraEnd { get; set; }

            /// <summary>The properties of the camera.</summary>
            public Dictionary<string, Property> Properties { get; set; } = new Dictionary<string, Property>();
        }

        private readonly record struct Property(int NameStart, int ValueStart, int End);

        private readonly record struct Edit(int Start, int Length, string Text);
    }
}
