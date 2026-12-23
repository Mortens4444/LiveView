namespace LiveView.Recording
{
    /// <summary>
    /// Where the picture changed at a comparison of the <see cref="MotionDetector"/>: the center of the changed pixels (0-1 from the left and from the top)
    /// and the part of them (0-1) at each edge of the picture (<see cref="MotionDetector.EdgeRows"/>, <see cref="MotionDetector.EdgeColumns"/>).
    /// When someone leaves the picture at the bottom, the last change is mostly at the bottom edge (see <see cref="PresetTracker"/>).
    /// </summary>
    public sealed class MotionRegion
    {
        public static readonly MotionRegion None = new MotionRegion(0, 0.5, 0.5, 0, 0, 0, 0);

        public MotionRegion(int changedPixels, double centerX, double centerY, double topShare, double bottomShare, double leftShare, double rightShare)
        {
            ChangedPixels = changedPixels;
            CenterX = centerX;
            CenterY = centerY;
            TopShare = topShare;
            BottomShare = bottomShare;
            LeftShare = leftShare;
            RightShare = rightShare;
        }

        public int ChangedPixels { get; }

        public double CenterX { get; }

        public double CenterY { get; }

        public double TopShare { get; }

        public double BottomShare { get; }

        public double LeftShare { get; }

        public double RightShare { get; }

        public override string ToString()
        {
            return $"{ChangedPixels} pixels, center {CenterX:0.00};{CenterY:0.00}, edges top {TopShare:0.00} bottom {BottomShare:0.00} left {LeftShare:0.00} right {RightShare:0.00}";
        }
    }
}
