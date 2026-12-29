using Android.Graphics;
using Android.Media;
using System.Runtime.InteropServices;

namespace LiveView.Agent.Maui;

/// <summary>
/// A picture as the camera gives it: the brightness of every pixel, and the color of every 2 x 2 pixels.
/// </summary>
internal sealed class YuvPicture
{
    private readonly int width;
    private readonly int height;
    private readonly byte[] brightness;
    private readonly byte[] blue;
    private readonly byte[] red;
    private readonly int brightnessStride;
    private readonly int colorStride;
    private readonly int colorStep;

    /// <summary>
    /// Copies the picture: the camera needs the memory of <paramref name="image"/> for the next ones.
    /// </summary>
    public YuvPicture(Android.Media.Image image)
    {
        width = image.Width;
        height = image.Height;
        var planes = image.GetPlanes()!;
        brightness = Copy(planes[0]);
        blue = Copy(planes[1]);
        red = Copy(planes[2]);
        brightnessStride = planes[0].RowStride;
        colorStride = planes[1].RowStride;
        colorStep = planes[1].PixelStride;
        foreach (var plane in planes)
        {
            plane.Dispose();
        }
    }

    /// <param name="rotation">How many degrees it has to be turned clockwise: 0, 90, 180 or 270.</param>
    public Bitmap ToBitmap(int rotation)
    {
        var isUpright = rotation % 180 == 0;
        var resultWidth = isUpright ? width : height;
        var resultHeight = isUpright ? height : width;

        // Where the first pixel goes, and how far the next one in the row and in the column is.
        var (first, right, down) = rotation switch
        {
            90 => (height - 1, height, -1),
            180 => (width * height - 1, -1, -width),
            270 => (height * (width - 1), -height, 1),
            _ => (0, 1, width)
        };

        var pixels = new int[width * height];
        for (var y = 0; y < height; y++)
        {
            var target = first + y * down;
            var source = y * brightnessStride;
            var colorRow = y / 2 * colorStride;
            for (var x = 0; x < width; x++, target += right)
            {
                // Full range BT.601, multiplied by 1024.
                var light = brightness[source + x] << 10;
                var color = colorRow + x / 2 * colorStep;
                var u = blue[color] - 128;
                var v = red[color] - 128;
                pixels[target] = (0xFF << 24)
                    | (ToByte(light + 1436 * v) << 16)
                    | (ToByte(light - 352 * u - 731 * v) << 8)
                    | ToByte(light + 1815 * u);
            }
        }

        return Bitmap.CreateBitmap(pixels, resultWidth, resultHeight, Bitmap.Config.Argb8888!)!;
    }

    private static int ToByte(int value)
    {
        return Math.Clamp(value >> 10, 0, 255);
    }

    private static byte[] Copy(Android.Media.Image.Plane plane)
    {
        using var buffer = plane.Buffer!;
        var result = new byte[buffer.Remaining()];
        Marshal.Copy(buffer.GetDirectBufferAddress(), result, 0, result.Length);
        return result;
    }
}
