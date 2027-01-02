namespace LiveView.WebApi.Dto
{
    /// <summary>A camera the caller may watch on a phone, see LiveController. It holds no address, URL or credentials.</summary>
    public record LiveCameraDto
    {
        public int Id { get; set; }

        public string? Name { get; set; }

        /// <summary>The name of the video server of the camera.</summary>
        public string? Server { get; set; }

        /// <summary>False: its picture cannot be shown on a phone, because it is not an MJPEG or an RTSP stream, a Kinect or the picture of an agent.</summary>
        public bool CanView { get; set; }

        /// <summary>The names of the PTZ functions (CameraFunctionType) that the camera has and the caller may use.</summary>
        public IReadOnlyList<string> Functions { get; set; } = Array.Empty<string>();
    }
}
