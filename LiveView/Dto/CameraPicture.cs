using System;

namespace LiveView.Dto
{
    public sealed class CameraPicture
    {
        public CameraPicture(byte[] content, DateTime timeUtc)
        {
            Content = content;
            TimeUtc = timeUtc;
        }

        /// <summary>JPEG, PNG or WebP.</summary>
        public byte[] Content { get; }

        /// <summary>When it has arrived.</summary>
        public DateTime TimeUtc { get; }
    }
}
