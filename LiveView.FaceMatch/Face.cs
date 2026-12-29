using OpenCvSharp;

namespace LiveView.FaceMatch
{
    /// <summary>A face found on a picture, in the picture's pixels.</summary>
    internal sealed class Face
    {
        public Rect2d Box { get; set; }

        /// <summary>The person's right eye, left eye, nose, right and left mouth corner.</summary>
        public Point2d[] Points { get; set; }

        /// <summary>The detector's score.</summary>
        public double Score { get; set; }
    }

    /// <summary>How far the face can be trusted (measured on the aligned crop).</summary>
    internal sealed class FaceMeasures
    {
        /// <summary>The distance of the eyes in the picture's pixels.</summary>
        public double Eyes { get; set; }

        /// <summary>The variance of the Laplacian.</summary>
        public double Sharpness { get; set; }

        public double Light { get; set; }

        public double Contrast { get; set; }

        public double Score { get; set; }
    }
}
