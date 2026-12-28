using System;
using System.Collections.Generic;

namespace LiveView.Recording
{
    /// <summary>The answer of GET /status of the recorder service.</summary>
    public sealed class RecorderStatus
    {
        public string MachineName { get; set; }

        /// <summary>The motion recording settings, as text.</summary>
        public string Options { get; set; }

        /// <summary>MotionRecording.Folder of the recorder: the folder of the cameras that have no own folder.</summary>
        public string DefaultFolder { get; set; }

        /// <summary>GET /camera/{id}/replay is served, see <see cref="CameraStreamServer"/>; false from an older recorder.</summary>
        public bool CanReplay { get; set; }

        /// <summary>PUT /camera/{id}/settings is served, see <see cref="CameraStreamServer"/>; false from an older recorder.</summary>
        public bool CanChangeCameras { get; set; }

        public List<RecorderCameraStatus> Cameras { get; set; } = new List<RecorderCameraStatus>();
    }

    /// <summary>One MJPEG camera the recorder can serve.</summary>
    public sealed class RecorderCameraStatus
    {
        public int Id { get; set; }

        public string Name { get; set; }

        /// <summary>What is turned on in the settings of the recorder; the other properties tell what happens now. Null from an older recorder.</summary>
        public RecorderCameraSwitches Settings { get; set; }

        /// <summary>Its motion is recorded (it is read all the time).</summary>
        public bool Recorded { get; set; }

        /// <summary>Everything is recorded, not only the motion.</summary>
        public bool Continuous { get; set; }

        /// <summary>Its sound is recorded with the videos, and it arrived in the last seconds.</summary>
        public bool ReceivingSound { get; set; }

        /// <summary>Its stream is being read (recorded, or watched by a camera window).</summary>
        public bool Connected { get; set; }

        /// <summary>Images arrived in the last seconds.</summary>
        public bool Receiving { get; set; }

        public DateTime? LastImageUtc { get; set; }

        /// <summary>Camera windows watching it through the recorder.</summary>
        public int Viewers { get; set; }

        /// <summary>A motion is being saved now.</summary>
        public bool Motion { get; set; }

        /// <summary>Motions since the recorder started: a motion that began and ended between two queries of the status is noticed by it. 0 from an older recorder.</summary>
        public int MotionCount { get; set; }

        /// <summary>Images saved since the recorder started.</summary>
        public int SavedImages { get; set; }

        /// <summary>Videos saved since the recorder started.</summary>
        public int SavedVideos { get; set; }

        /// <summary>Where its images are saved (only for a recorded camera).</summary>
        public string Folder { get; set; }
    }
}
