using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace LiveView.Core.Services.VideoControl
{
    /// <summary>What LiveView asks from LiveView.VideoControl.exe (mode "server"). It goes on the standard input: the password must not be a command line argument.</summary>
    public sealed class VideoServerRequest
    {
        public string Address { get; set; }

        public string Username { get; set; }

        public string Password { get; set; }

        public int TimeoutMs { get; set; }
    }

    /// <summary>A value of the video control: JSON would not keep its type, and LiveView casts it back.</summary>
    public sealed class VideoValue
    {
        public TypeCode Type { get; set; }

        public string Text { get; set; }

        public static VideoValue[] From(object values)
        {
            return (values as object[])?.Select(value => new VideoValue
            {
                Type = Convert.GetTypeCode(value),
                Text = Convert.ToString(value, CultureInfo.InvariantCulture)
            }).ToArray();
        }

        /// <returns>Null when the control gave no array.</returns>
        public static object[] ToObjects(VideoValue[] values)
        {
            return values?.Select(value => value.Type == TypeCode.Empty || value.Type == TypeCode.DBNull || value.Type == TypeCode.Object
                ? (object)value.Text
                : Convert.ChangeType(value.Text, value.Type, CultureInfo.InvariantCulture)).ToArray();
        }
    }

    public sealed class VideoServerCameraInfo
    {
        public string Guid { get; set; }

        public string Name { get; set; }

        public VideoValue[] Status { get; set; }
    }

    public sealed class VideoServerAnswer
    {
        /// <summary>0: connected. <see cref="NoAnswer"/>: the server did not answer in time. Otherwise the error code of the video control.</summary>
        public int ErrorCode { get; set; }

        public const int NoAnswer = -1;

        public List<VideoServerCameraInfo> Cameras { get; set; } = new List<VideoServerCameraInfo>();

        public VideoValue[] RecorderStatus { get; set; }
    }
}
