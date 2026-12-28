using System;

namespace LiveView.Dto
{
    /// <summary>How a picture is shown. Every value is 0 when nothing is changed, so two of them can be added.</summary>
    /// <param name="Zoom">Doublings: 1 is twice as large as the picture that fits in its place, -1 is half as large.</param>
    /// <param name="Angle">Degrees, clockwise.</param>
    /// <param name="X">The distance of the middle of the picture from the middle of its place, in heights of the place.</param>
    /// <param name="Y">See <paramref name="X"/>.</param>
    /// <param name="Brightness">From -1 (black) to 1 (white).</param>
    /// <param name="Contrast">From -1 to 1.</param>
    public readonly record struct PictureView(float Zoom = 0, float Angle = 0, float X = 0, float Y = 0, float Brightness = 0, float Contrast = 0)
    {
        public const float MinimumZoom = -2;
        public const float MaximumZoom = 5;

        public float Scale => MathF.Pow(2, Zoom);

        /// <summary>Zooms so that the point (in the units of <see cref="X"/>) stays in its place.</summary>
        public PictureView ZoomAt(float zoom, float x, float y)
        {
            var result = this with { Zoom = Math.Clamp(Zoom + zoom, MinimumZoom, MaximumZoom) };
            var ratio = result.Scale / Scale;
            return result with { X = x - (x - X) * ratio, Y = y - (y - Y) * ratio };
        }

        /// <summary>Rotates around the middle of the place, so the part that is looked at stays there.</summary>
        public PictureView Rotate(float angle)
        {
            var (sin, cos) = MathF.SinCos(angle * MathF.PI / 180);
            return this with { Angle = MathF.IEEERemainder(Angle + angle, 360), X = X * cos - Y * sin, Y = X * sin + Y * cos };
        }

        public PictureView Move(float x, float y)
        {
            return this with { X = X + x, Y = Y + y };
        }

        public PictureView ChangeColors(float brightness, float contrast)
        {
            return this with { Brightness = Math.Clamp(Brightness + brightness, -1, 1), Contrast = Math.Clamp(Contrast + contrast, -1, 1) };
        }
    }
}
