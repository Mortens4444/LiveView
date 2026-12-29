using LiveView.Core.Services;
using LiveView.Core.Services.FaceMatch;
using System;
using System.IO;

namespace LiveView.FaceMatch
{
    internal static class Program
    {
        /// <summary>Answers the requests one after the other until LiveView closes the input, also when LiveView was killed.</summary>
        private static void Main()
        {
            using (var input = new BufferedStream(Console.OpenStandardInput()))
            using (var output = new BufferedStream(Console.OpenStandardOutput()))
            using (var matcher = new FaceMatcher())
            {
                for (var request = MessageProtocol.Read<FaceMatchRequest>(input); request != null; request = MessageProtocol.Read<FaceMatchRequest>(input))
                {
                    MessageProtocol.Write(output, matcher.Match(request));
                }
            }
        }
    }
}
