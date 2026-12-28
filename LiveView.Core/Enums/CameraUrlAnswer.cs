namespace LiveView.Core.Enums
{
    /// <summary>What a camera answers to a URL that may be its stream. The better one is the greater one.</summary>
    public enum CameraUrlAnswer
    {
        /// <summary>It cannot be reached, or it does not answer in time.</summary>
        NoAnswer,

        /// <summary>It answers, but it does not have such a URL.</summary>
        NotFound,

        /// <summary>It has the URL, but that is not a picture (e.g. a web page).</summary>
        NoPicture,

        /// <summary>The user name or the password is wrong (or the camera needs them).</summary>
        Unauthorized,

        /// <summary>One still picture.</summary>
        Image,

        /// <summary>Video, e.g. RTSP or ASF.</summary>
        Stream,

        /// <summary>Video as JPEG pictures over HTTP, the MortoGraphy mode shows it.</summary>
        Mjpeg
    }
}
