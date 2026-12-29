using LiveView.Core.Services.Depth;
using System;
using System.IO;

namespace LiveView.Depth
{
    internal static class Program
    {
        /// <summary>Answers the requests one after the other until LiveView closes the input, also when LiveView was killed.</summary>
        private static void Main()
        {
            using (var input = new BufferedStream(Console.OpenStandardInput()))
            using (var output = new BufferedStream(Console.OpenStandardOutput()))
            using (var calculator = new DepthCalculator())
            {
                for (var request = DepthRequest.Read(input); request != null; request = DepthRequest.Read(input))
                {
                    calculator.Calculate(request).Write(output);
                    output.Flush();
                }
            }
        }
    }
}
