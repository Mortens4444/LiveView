using System;
using System.IO;

namespace LiveView.Core.Services.Depth
{
    /// <summary>What LiveView asks from LiveView.Depth.exe: the depth of a picture, measured with a second camera when there is one.</summary>
    public sealed class DepthRequest
    {
        /// <summary>The picture (JPEG, PNG or WebP) of the camera.</summary>
        public byte[] Picture { get; set; }

        /// <summary>The picture of the camera beside it, null when the depth is only estimated from one picture.</summary>
        public byte[] SecondPicture { get; set; }

        /// <summary>The angle of view (degrees) along the longer side of the picture.</summary>
        public double Angle { get; set; }

        public double SecondAngle { get; set; }

        /// <summary>The distance of the two cameras in metres.</summary>
        public double Distance { get; set; }

        /// <summary>Finds out again how the cameras stand. Otherwise that is only done for the first picture, and when the settings change or a camera was moved.</summary>
        public bool Align { get; set; }

        public void Write(Stream stream)
        {
            using (var writer = DepthProtocol.CreateWriter(stream))
            {
                DepthProtocol.WriteBytes(writer, Picture);
                DepthProtocol.WriteBytes(writer, SecondPicture);
                writer.Write(Angle);
                writer.Write(SecondAngle);
                writer.Write(Distance);
                writer.Write(Align);
            }
        }

        /// <returns>Null at the end of the stream: LiveView has closed it.</returns>
        public static DepthRequest Read(Stream stream)
        {
            try
            {
                using (var reader = DepthProtocol.CreateReader(stream))
                {
                    return new DepthRequest
                    {
                        Picture = DepthProtocol.ReadBytes(reader),
                        SecondPicture = DepthProtocol.ReadBytes(reader),
                        Angle = reader.ReadDouble(),
                        SecondAngle = reader.ReadDouble(),
                        Distance = reader.ReadDouble(),
                        Align = reader.ReadBoolean()
                    };
                }
            }
            catch (EndOfStreamException)
            {
                return null;
            }
        }
    }
}
