using System;
using System.Collections.Generic;
using System.Linq;

namespace LiveView.Services
{
    /// <summary>Limits how many times the same camera or sequence can be restarted, so one that always crashes does not start again forever.</summary>
    public class RestartLimiter
    {
        private readonly Dictionary<string, List<DateTime>> restarts = new Dictionary<string, List<DateTime>>();
        private readonly int maxRestarts;
        private readonly TimeSpan interval;

        public RestartLimiter(int maxRestarts, TimeSpan interval)
        {
            this.maxRestarts = maxRestarts;
            this.interval = interval;
        }

        /// <summary>Counts the restart too, when it is allowed.</summary>
        public bool TryRestart(string name, DateTime utcNow)
        {
            lock (restarts)
            {
                var recentRestarts = restarts.TryGetValue(name, out var times)
                    ? times.Where(time => utcNow - time < interval).ToList()
                    : new List<DateTime>();
                var allowed = recentRestarts.Count < maxRestarts;
                if (allowed)
                {
                    recentRestarts.Add(utcNow);
                }

                restarts[name] = recentRestarts;
                return allowed;
            }
        }
    }
}
