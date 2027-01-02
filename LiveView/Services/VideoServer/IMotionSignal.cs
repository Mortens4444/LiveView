using System;

namespace LiveView.Services.VideoServer
{
    /// <summary>The motion of a camera, measured by its video server. Its events come on the thread of its window.</summary>
    public interface IMotionSignal
    {
        event EventHandler Connected;

        /// <summary>The connection is lost, or it could not be made.</summary>
        event EventHandler Disconnected;

        /// <summary>The size of the motion now; only while it is connected.</summary>
        int Motion { get; }

        void Connect();
    }
}
