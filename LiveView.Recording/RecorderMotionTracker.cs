using System.Collections.Generic;
using System.Linq;

namespace LiveView.Recording
{
    /// <summary>Tells from the consecutive answers of GET /status on which recorded cameras a motion started.</summary>
    public sealed class RecorderMotionTracker
    {
        private Dictionary<int, RecorderCameraStatus> previous = new Dictionary<int, RecorderCameraStatus>();

        /// <summary>
        /// The cameras whose motion started since the previous status. A camera seen for the first time counts when it has motion now.
        /// A null status (the recorder did not answer) changes nothing.
        /// </summary>
        public IReadOnlyList<RecorderCameraStatus> Update(RecorderStatus status)
        {
            if (status?.Cameras == null)
            {
                return new List<RecorderCameraStatus>();
            }

            var started = status.Cameras.Where(camera => camera.Recorded && IsStarted(camera)).ToList();
            previous = status.Cameras.GroupBy(camera => camera.Id).ToDictionary(group => group.Key, group => group.Last());
            return started;
        }

        /// <summary>Forgets the previous status: the motions until the next one are not reported later.</summary>
        public void Reset()
        {
            previous.Clear();
        }

        private bool IsStarted(RecorderCameraStatus camera)
        {
            if (!previous.TryGetValue(camera.Id, out var before))
            {
                return camera.Motion;
            }

            return (camera.Motion && !before.Motion) || camera.MotionCount > before.MotionCount;
        }
    }
}
