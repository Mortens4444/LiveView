using Database.Enums;
using Database.Models;
using Database.Services;
using LiveView.Core.Services;
using LiveView.Recording;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace LiveView.Services
{
    /// <summary>
    /// The custom commands (URLs) that a kind of cameras knows, from a file of Resources/CameraCommands. The lines of a file:
    /// <para>Detect|URL|text: the camera is of this kind when its answer to the URL contains the text (the URL must not change anything in the camera).</para>
    /// <para>Detect|onvif://address: the camera says that it can be moved with ONVIF.</para>
    /// <para>StreamUrl|text: for a camera that cannot be asked, its stream URL contains the text.</para>
    /// <para>PTZ_Up|URL: a command, the name of a <see cref="CameraFunctionType"/>.</para>
    /// </summary>
    public class CameraCommandSet
    {
        private const string TargetNamespace = "LiveView.Resources.CameraCommands.";
        private const int TimeoutMs = 3000;

        private string detectUrl;
        private string detectText;
        private readonly List<string> streamUrlParts = new List<string>();
        private readonly List<KeyValuePair<CameraFunctionType, string>> commands = new List<KeyValuePair<CameraFunctionType, string>>();

        public string Name { get; private set; }

        public IReadOnlyList<KeyValuePair<CameraFunctionType, string>> Commands => commands;

        public static List<CameraCommandSet> GetAll()
        {
            return Assembly.GetExecutingAssembly().GetManifestResourceNames()
                .Where(resource => resource.StartsWith(TargetNamespace, StringComparison.Ordinal))
                .Select(resource => Parse(Path.GetFileNameWithoutExtension(resource).Substring(TargetNamespace.Length), ResourceHelper.ReadEmbeddedResourceByLines(resource)))
                .ToList();
        }

        /// <summary>Asks the camera which commands it knows (it takes some seconds when it does not answer). Null when none of the lists is about it.</summary>
        public static CameraCommandSet Find(Camera camera)
        {
            // First the ones that can be recognized without a login: a wrong password may lock the camera.
            var commandSets = GetAll().OrderBy(commandSet => commandSet.detectUrl.Contains(CameraUrl.PasswordPlaceholder)).ToList();
            return commandSets.FirstOrDefault(commandSet => commandSet.IsKnownBy(camera))
                ?? commandSets.FirstOrDefault(commandSet => commandSet.streamUrlParts.Any(part => camera.StreamUrl?.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0));
        }

        private bool IsKnownBy(Camera camera)
        {
            if (OnvifPtz.IsCommand(detectUrl.Replace(CameraUrl.IpAddressPlaceholder, "camera", StringComparison.Ordinal)))
            {
                return OnvifPtz.IsSupportedAsync(CameraUrl.Resolve(detectUrl, camera), TimeSpan.FromMilliseconds(TimeoutMs)).GetAwaiter().GetResult();
            }

            return !String.IsNullOrWhiteSpace(camera.IpAddress) && UriCaller.GetText(CameraUrl.Resolve(detectUrl, camera), TimeoutMs)?.Contains(detectText) == true;
        }

        private static CameraCommandSet Parse(string name, IEnumerable<string> lines)
        {
            var result = new CameraCommandSet { Name = name };
            foreach (var line in lines.Where(line => !String.IsNullOrWhiteSpace(line) && !line.StartsWith("#", StringComparison.Ordinal)))
            {
                var columns = line.Split('|');
                switch (columns[0])
                {
                    case "Detect":
                        result.detectUrl = columns[1];
                        result.detectText = columns.ElementAtOrDefault(2);
                        break;
                    case "StreamUrl":
                        result.streamUrlParts.Add(columns[1]);
                        break;
                    default:
                        result.commands.Add(new KeyValuePair<CameraFunctionType, string>((CameraFunctionType)Enum.Parse(typeof(CameraFunctionType), columns[0]), columns[1]));
                        break;
                }
            }
            return result;
        }
    }
}
