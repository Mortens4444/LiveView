using Mtf.LanguageService;
using System;
using System.IO;

namespace LiveView.Services
{
    /// <summary>A 3D model in one file (binary glTF).</summary>
    public static class GlbFile
    {
        public static bool HasExtension(string fileName)
        {
            return String.Equals(Path.GetExtension(fileName), ".glb", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsGlb(byte[] content)
        {
            return content != null && content.AsSpan().StartsWith("glTF"u8);
        }

        /// <param name="error">Why the file cannot be used (translated), null when it can.</param>
        /// <returns>The content of the file, null when it cannot be used.</returns>
        public static byte[] Read(string fileName, int maxSizeInMegabytes, out string error)
        {
            if (new FileInfo(fileName).Length > maxSizeInMegabytes * 1024L * 1024L)
            {
                error = Lng.FormattedElem("The 3D model is too large, the largest size is {0} MB.", args: maxSizeInMegabytes);
                return null;
            }

            var content = File.ReadAllBytes(fileName);
            error = IsGlb(content) ? null : Lng.Elem("This file is not a glb file (binary glTF).");
            return error == null ? content : null;
        }
    }
}
