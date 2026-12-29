using System;
using System.Collections.Generic;

namespace LiveView.Dto
{
    /// <summary>What an agent sent about itself when it registered.</summary>
    public class AgentInfo
    {
        public string HostName { get; set; }

        /// <summary>0: it has no VNC server (e.g. a phone).</summary>
        public ushort VncServerPort { get; set; }

        /// <summary>Where the sound of its VNC server is (VncSound); 0: it shares none, or it is older.</summary>
        public ushort VncSoundPort { get; set; }

        /// <summary>It is a phone that can take part in a video call.</summary>
        public bool CanBeCalled { get; set; }

        /// <summary>The URLs of its screen cameras, without the user name and the password.</summary>
        public IReadOnlyList<string> ScreenAddresses { get; set; } = Array.Empty<string>();
    }
}
