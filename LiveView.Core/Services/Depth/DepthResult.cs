using System;
using System.IO;

namespace LiveView.Core.Services.Depth
{
    /// <summary>The answer of LiveView.Depth.exe: a picture with the distance of its points.</summary>
    public sealed class DepthResult
    {
        /// <summary>Why there is no depth (English, a text of the language file), null when there is.</summary>
        public string Error { get; set; }

        /// <summary>The size of <see cref="Depths"/>.</summary>
        public int Width { get; set; }

        public int Height { get; set; }

        /// <summary>The focal length and the centre of the picture, in the pixels of <see cref="Depths"/>: they tell where a point is in the space.</summary>
        public double FocalLength { get; set; }

        public double CenterX { get; set; }

        public double CenterY { get; set; }

        /// <summary>The distances are in metres, from two cameras. Otherwise they only tell what is nearer.</summary>
        public bool IsMeasured { get; set; }

        /// <summary>The picture (JPEG) that belongs to the depths. With two cameras it is not the original one: it is turned to look in the same direction as the other.</summary>
        public byte[] Picture { get; set; }

        /// <summary>32-bit floating point numbers (little endian), row by row: the distance along the axis of the camera, 0 where it is not known. Negative where the cameras did not see it, only the model estimated it.</summary>
        public byte[] Depths { get; set; }

        public void Write(Stream stream)
        {
            using (var writer = DepthProtocol.CreateWriter(stream))
            {
                writer.Write(Error ?? String.Empty);
                writer.Write(Width);
                writer.Write(Height);
                writer.Write(FocalLength);
                writer.Write(CenterX);
                writer.Write(CenterY);
                writer.Write(IsMeasured);
                DepthProtocol.WriteBytes(writer, Picture);
                DepthProtocol.WriteBytes(writer, Depths);
            }
        }

        public static DepthResult Read(Stream stream)
        {
            using (var reader = DepthProtocol.CreateReader(stream))
            {
                var error = reader.ReadString();
                return new DepthResult
                {
                    Error = error.Length == 0 ? null : error,
                    Width = reader.ReadInt32(),
                    Height = reader.ReadInt32(),
                    FocalLength = reader.ReadDouble(),
                    CenterX = reader.ReadDouble(),
                    CenterY = reader.ReadDouble(),
                    IsMeasured = reader.ReadBoolean(),
                    Picture = DepthProtocol.ReadBytes(reader),
                    Depths = DepthProtocol.ReadBytes(reader)
                };
            }
        }
    }
}
