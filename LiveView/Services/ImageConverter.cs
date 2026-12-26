using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace LiveView.Services
{
    public static class ImageConverter
    {
        public static Image ByteArrayToImage(byte[] byteArray)
        {
            if (byteArray == null)
            {
                return null;
            }

            // GDI+ needs the stream during the whole lifetime of the image: with a disposed stream a JPEG or BMP image cannot be saved again.
            return Image.FromStream(new MemoryStream(byteArray));
        }

        public static byte[] ImageToByteArray(Image image, ImageFormat format = null)
        {
            if (image == null)
            {
                return null;
            }

            using (var ms = new MemoryStream())
            {
                using (var clonedImage = (Image)image.Clone())
                {
                    try
                    {
                        clonedImage.Save(ms, format ?? clonedImage.RawFormat);
                    }
                    catch
                    {
                        clonedImage.Save(ms, ImageFormat.Png);
                    }
                    return ms.ToArray();
                }
            }
        }
    }
}
