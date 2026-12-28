using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LiveView.Recording
{
    /// <summary>
    /// The settings file of the recorder service (recorder.json): the port, the motion recording settings and the cameras.
    /// The service reads it again when it changes, nothing needs a restart (except <see cref="Port"/>).
    /// The camera passwords are in it: only the service and the administrators should be able to read it.
    /// </summary>
    public sealed class RecorderSettings
    {
        public const int DefaultPort = 4445;

        public static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            PropertyNameCaseInsensitive = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            // The file is read and edited by people: "&" stays "&" in a URL (not &). It is never embedded in HTML.
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        /// <summary>The HTTPS port the camera windows (of every computer) use. Changing it needs a restart of the service.</summary>
        public int Port { get; set; } = DefaultPort;

        /// <summary>The address the camera windows of other computers use; empty: the computer name.</summary>
        public string PublicAddress { get; set; }

        /// <summary>The folder of the log files; empty: the default folder of the platform.</summary>
        public string LogFolder { get; set; }

        public MotionRecordingOptions MotionRecording { get; set; } = new MotionRecordingOptions();

        public List<RecorderCamera> Cameras { get; set; } = new List<RecorderCamera>();

        /// <summary>Reads and checks the file. Throws <see cref="InvalidDataException"/> when it is not valid (the message tells why).</summary>
        public static RecorderSettings Load(string path)
        {
            return Parse(File.ReadAllText(path), path);
        }

        /// <summary>Reads and checks the text of a settings file. Throws <see cref="InvalidDataException"/> when it is not valid (the message tells why).</summary>
        public static RecorderSettings Parse(string json, string path = "recorder.json")
        {
            RecorderSettings settings;
            try
            {
                settings = JsonSerializer.Deserialize<RecorderSettings>(json, JsonOptions);
            }
            catch (JsonException ex)
            {
                throw new InvalidDataException($"{path} is not valid JSON: {ex.Message}", ex);
            }

            if (settings == null)
            {
                throw new InvalidDataException($"{path} is empty.");
            }

            settings.Validate();
            return settings;
        }

        /// <summary>Writes the file (through a temporary file, so the service never reads a half written one).</summary>
        public void Save(string path)
        {
            var folder = Path.GetDirectoryName(Path.GetFullPath(path));
            Directory.CreateDirectory(folder);
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(this, JsonOptions), new UTF8Encoding(false));
            File.Move(temporary, path, true);
        }

        /// <summary>Corrects the values out of range and throws <see cref="InvalidDataException"/> for errors that cannot be corrected.</summary>
        public void Validate()
        {
            if (Port < 1 || Port > 65535)
            {
                throw new InvalidDataException($"Port must be between 1 and 65535, not {Port}.");
            }

            MotionRecording = (MotionRecording ?? new MotionRecordingOptions()).Normalize();
            Cameras = (Cameras ?? new List<RecorderCamera>()).Where(camera => camera != null).ToList();
            foreach (var camera in Cameras)
            {
                camera.Tracking?.Normalize();
            }
            var duplicate = Cameras.GroupBy(camera => camera.Id).FirstOrDefault(group => group.Count() > 1);
            if (duplicate != null)
            {
                throw new InvalidDataException($"The camera id {duplicate.Key} is used more than once.");
            }
        }

        /// <summary>The settings that apply to every camera, as text, to see in the log what changed.</summary>
        public override string ToString()
        {
            return $"port: {Port}, address: {(String.IsNullOrWhiteSpace(PublicAddress) ? "the computer name" : PublicAddress)}, {Cameras.Count} cameras ({Cameras.Count(camera => camera.Record)} recorded), {MotionRecording}";
        }
    }
}
