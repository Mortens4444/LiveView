namespace LiveView.Recording
{
    /// <summary>What LiveView can turn on and off at a camera of the recorder, see the properties of the same name of <see cref="RecorderCamera"/>.</summary>
    public class RecorderCameraSwitches
    {
        public bool Record { get; set; }

        public bool Continuous { get; set; }

        public bool Sound { get; set; }
    }

    /// <summary>
    /// The body of PUT /camera/{id}/settings of the recorder service (JSON). Only the switches of a camera that is in the settings of the recorder already are changed;
    /// a new one is added with the other properties, which are needed only then.
    /// </summary>
    public sealed class RecorderCameraSettings : RecorderCameraSwitches
    {
        /// <summary>Only for a new camera: a known one keeps the name that it has in the recorder.</summary>
        public string Name { get; set; }

        /// <summary>Null: the URL, the username and the password of a known camera stay as they are.</summary>
        public string Url { get; set; }

        public string UserName { get; set; }

        public string Password { get; set; }
    }
}
