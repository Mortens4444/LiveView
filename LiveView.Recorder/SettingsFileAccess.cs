using System;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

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

        /// <summary>
        /// Writes the file through a temporary one, so nobody reads a half written file. The new file has the permissions of the old one from its first byte:
        /// the ones of the folder let every user of the computer read it. The service needs a right to the folder, the file itself may be read only for it.
        /// </summary>
        public static void Replace(string path, string content)
        {
            var temporary = path + ".tmp";
            File.Delete(temporary);
            try
            {
                using (var stream = CreateWithAccessOf(path, temporary))
                {
                    stream.Write(new UTF8Encoding(false).GetBytes(content));
                }

                File.Move(temporary, path, true);
            }
            finally
            {
                File.Delete(temporary);
            }
        }

        private static FileStream CreateWithAccessOf(string path, string newPath)
        {
            if (OperatingSystem.IsWindows())
            {
                var security = new FileSecurity();
                security.SetSecurityDescriptorBinaryForm(new FileInfo(path).GetAccessControl(AccessControlSections.Access).GetSecurityDescriptorBinaryForm(), AccessControlSections.Access);
                return new FileInfo(newPath).Create(FileMode.CreateNew, FileSystemRights.WriteData, FileShare.None, 4096, FileOptions.None, security);
            }

            return new FileStream(newPath, new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None, UnixCreateMode = File.GetUnixFileMode(path) });
        }
    }
}
