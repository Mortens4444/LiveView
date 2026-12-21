using System;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;

namespace LiveView.Recorder
{
    /// <summary>The settings file holds the camera passwords: only the service (the account it runs as) and the administrators may read it.</summary>
    internal static class SettingsFileAccess
    {
        public static void Restrict(string path)
        {
            if (OperatingSystem.IsWindows())
            {
                var security = new FileSecurity();
                // Not inherited from the folder (the users of the computer can read %ProgramData%).
                security.SetAccessRuleProtection(true, false);
                security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl, AccessControlType.Allow));
                security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), FileSystemRights.FullControl, AccessControlType.Allow));
                using (var identity = WindowsIdentity.GetCurrent())
                {
                    security.AddAccessRule(new FileSystemAccessRule(identity.User, FileSystemRights.Modify, AccessControlType.Allow));
                }

                new FileInfo(path).SetAccessControl(security);
                return;
            }

            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead);
        }
    }
}
