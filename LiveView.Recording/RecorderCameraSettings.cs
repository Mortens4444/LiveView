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
        public string Name { get; set; }

        public string Url { get; set; }

        public string UserName { get; set; }

        public string Password { get; set; }
    }
}
