using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Serialization;

namespace LiveView.Recording
{
    /// <summary>A camera of the recorder settings (recorder.json): its stream is served to the camera windows and, when <see cref="Record"/> is set, its motion is recorded.</summary>
    public sealed class RecorderCamera
    {
        /// <summary>
        /// The id of the camera in LiveView: the camera windows ask for its stream with it (GET /camera/{Id}).
        /// A camera that is not in LiveView can have any id that is unique in the file.
        /// </summary>
        public int Id { get; set; }

        /// <summary>Shown in the log and in the status; it names the folder of the images when the camera has no own <see cref="Folder"/>.</summary>
        public string Name { get; set; }

        /// <summary>HTTP(S) MJPEG stream of the camera, e.g. http://192.168.0.10/videostream.cgi. Or an RTSP stream, e.g. rtsp://192.168.0.10:554/stream (see <see cref="RtspStream"/>). Credentials may be in it (user:password@host) too. <see cref="KinectCamera.Url"/>: the Kinect of this computer.</summary>
        public string Url { get; set; }

        public string UserName { get; set; }

        public string Password { get; set; }

        /// <summary>True: its motion is recorded (the stream is read all the time). False: the stream is only served to the camera windows, while they watch it.</summary>
        public bool Record { get; set; } = true;

        /// <summary>
        /// True: everything is recorded as a video, not only the motion (<see cref="MotionRecordingOptions.MaxVideoMinutes"/> long files). The motion is still noticed
        /// (popup windows, <see cref="Tracking"/>), and its images are saved when <see cref="MotionRecordingOptions.SaveImages"/> is set.
        /// </summary>
        public bool Continuous { get; set; }

        /// <summary>
        /// True: the videos have sound too. The Netwave cameras (Foscam FI89xx, Maginon IPC...) can send that of their microphone, see <see cref="NetwaveSoundReader"/>,
        /// and the screens of a LiveView agent that of their computer, see <see cref="ScreenSoundReader"/>.
        /// </summary>
        public bool Sound { get; set; }

        /// <summary>
        /// The images of the camera are saved to Folder\yyyy-MM-dd\HH-mm-ss.fff.jpg. Empty: to MotionRecording.Folder\camera name\yyyy-MM-dd\ (see <see cref="MotionRecordingOptions.Folder"/>).
        /// </summary>
        public string Folder { get; set; }

        /// <summary>The motion threshold of this camera (see <see cref="MotionRecordingOptions.MinimumChangedPercent"/>); null: the common MotionRecording value.</summary>
        public double? MinimumChangedPercent { get; set; }

        /// <summary>The pixel noise threshold of this camera (see <see cref="MotionRecordingOptions.NoiseThreshold"/>); null: the common MotionRecording value.</summary>
        public int? NoiseThreshold { get; set; }

        /// <summary>Follows a person with the presets of the camera (only when <see cref="Record"/> is set); null: the camera does not move.</summary>
        public PresetTrackingOptions Tracking { get; set; }

        /// <summary>True when <see cref="Tracking"/> can move the camera: it has a home position or an exit position.</summary>
        [JsonIgnore]
        public bool HasTracking => Tracking != null && (!String.IsNullOrWhiteSpace(Tracking.HomeUrl) || Tracking.BottomExitUrls?.Count > 0);

        /// <summary>True when the camera has a motion threshold of its own, see <see cref="MotionRecordingOptions.ForCamera"/>.</summary>
        [JsonIgnore]
        public bool HasOwnMotionThresholds => MinimumChangedPercent.HasValue || NoiseThreshold.HasValue;

        [JsonIgnore]
        public string Description => $"'{DisplayName}' (id: {Id})";

        [JsonIgnore]
        public string DisplayName => String.IsNullOrWhiteSpace(Name) ? $"Camera {Id}" : Name.Trim();

        /// <summary>The camera name usable as a folder name (invalid characters replaced).</summary>
        [JsonIgnore]
        public string FolderName
        {
            get
            {
                var invalidCharacters = Path.GetInvalidFileNameChars().Concat(new[] { '\\', '/', ':', '*', '?', '"', '<', '>', '|' }).ToArray();
                var name = new String(DisplayName.Select(character => invalidCharacters.Contains(character) ? '_' : character).ToArray()).TrimEnd('.', ' ');
                return name.Length == 0 ? $"Camera {Id}" : name;
            }
        }

        /// <summary>Everything the stream and the recording of the camera depend on: a change restarts the camera.</summary>
        [JsonIgnore]
        public string Fingerprint => String.Join("\n", Id, Name, Url, UserName, Password, Record, Continuous, Sound, Folder,
            MinimumChangedPercent?.ToString("R", CultureInfo.InvariantCulture), NoiseThreshold?.ToString(CultureInfo.InvariantCulture), Tracking?.Fingerprint);
    }
}
