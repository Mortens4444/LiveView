using System;

namespace LiveView.Depth
{
    /// <summary>The pictures are not good for it: the operator can do something about it.</summary>
    internal sealed class DepthException : Exception
    {
        /// <param name="message">A text of the language file.</param>
        public DepthException(string message)
            : base(message)
        {
        }
    }
}
