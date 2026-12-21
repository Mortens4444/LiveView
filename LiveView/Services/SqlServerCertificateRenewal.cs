using Microsoft.Data.SqlClient;
using Mtf.MessageBoxes;
using Mtf.MessageBoxes.Enums;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace LiveView.Services
{
    /// <summary>
    /// LiveView connects to the SQL Server with Encrypt=True and validates its certificate. When the certificate of a local instance
    /// expired or is not trusted, the database cannot be used at all; the user is offered to renew it (Scripts\RenewSqlServerCertificate.ps1,
    /// run as administrator) instead of starting in in-memory mode.
    /// </summary>
    public static class SqlServerCertificateRenewal
    {
        /// <summary>The question closes itself with "No", so an unattended start goes on in in-memory mode.</summary>
        private const int QuestionTimeoutInMs = 60000;

        private const int ErrorCancelled = 1223;

        // Certificate errors of SChannel and of the certificate chain validation (HRESULT values).
        private static readonly int[] CertificateErrors =
        {
            unchecked((int)0x80090328), // SEC_E_CERT_EXPIRED
            unchecked((int)0x800B0101), // CERT_E_EXPIRED
            unchecked((int)0x80090325), // SEC_E_UNTRUSTED_ROOT
            unchecked((int)0x800B0109), // CERT_E_UNTRUSTEDROOT
            unchecked((int)0x80090322), // SEC_E_WRONG_PRINCIPAL
            unchecked((int)0x800B010F)  // CERT_E_CN_NO_MATCH
        };

        public static string ScriptPath => Path.Combine(AppContext.BaseDirectory, "Scripts", "RenewSqlServerCertificate.ps1");

        /// <summary>
        /// Windows PowerShell from System32. Not Sysnative: that alias of the 64-bit System32 exists only for a 32-bit process, and a program started
        /// as administrator ("runas") is started by the 64-bit elevation service, which does not know it (ERROR_PATH_NOT_FOUND).
        /// Whether the 32-bit or the 64-bit PowerShell starts does not matter: the script reads and writes the 64-bit view of the registry itself.
        /// </summary>
        public static string PowerShellPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            "System32", "WindowsPowerShell", "v1.0", "powershell.exe");

        /// <summary>
        /// When <paramref name="exception"/> is a certificate error of a local SQL Server instance, asks the user whether to renew the certificate,
        /// and renews it. True when it was renewed: the connection can be tried again.
        /// </summary>
        public static bool OfferRenewal(Exception exception, string connectionString)
        {
            if (!IsCertificateError(exception) || !TryGetLocalInstance(connectionString, out var instanceName) || !File.Exists(ScriptPath))
            {
                return false;
            }

            var question = $"The certificate of the SQL Server ({instanceName}) cannot be accepted:{Environment.NewLine}{exception.GetBaseException().Message}{Environment.NewLine}{Environment.NewLine}" +
                "LiveView can create a new certificate for it (valid for 10 years) and restart the SQL Server. This needs administrator rights." + Environment.NewLine + Environment.NewLine +
                "Renew the certificate now?";
            Console.Error.WriteLine($"Asking whether to renew the certificate of the SQL Server ({instanceName}).");
            using (var owner = new TopMostDialogOwner())
            {
                if (ConfirmBox.Show(owner.Form, "SQL Server certificate", question, QuestionTimeoutInMs, Decide.No) != System.Windows.Forms.DialogResult.Yes)
                {
                    return false;
                }
            }

            try
            {
                var startInfo = new ProcessStartInfo(PowerShellPath, $"-NoProfile -ExecutionPolicy Bypass -File \"{ScriptPath}\" -InstanceName \"{instanceName}\"")
                {
                    UseShellExecute = true,
                    Verb = "runas"
                };
                using (var process = Process.Start(startInfo))
                {
                    process.WaitForExit();
                    if (process.ExitCode != 0)
                    {
                        return false;
                    }
                }

                // The pool may remember the failed attempts for a while.
                SqlConnection.ClearAllPools();
                return true;
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
            {
                // The user did not allow the administrator rights.
                return false;
            }
        }

        public static bool IsCertificateError(Exception exception)
        {
            for (var current = exception; current != null; current = current.InnerException)
            {
                if (current is Win32Exception win32Exception && (CertificateErrors.Contains(win32Exception.NativeErrorCode) || CertificateErrors.Contains(win32Exception.HResult)))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The instance name ("SQLEXPRESS", or "MSSQLSERVER" for the default instance) when the server runs on this computer.</summary>
        public static bool TryGetLocalInstance(string connectionString, out string instanceName)
        {
            instanceName = null;
            if (String.IsNullOrWhiteSpace(connectionString))
            {
                return false;
            }

            string dataSource;
            try
            {
                dataSource = new SqlConnectionStringBuilder(connectionString).DataSource ?? String.Empty;
            }
            catch (ArgumentException)
            {
                return false;
            }

            if (dataSource.StartsWith("tcp:", StringComparison.OrdinalIgnoreCase) || dataSource.StartsWith("np:", StringComparison.OrdinalIgnoreCase))
            {
                dataSource = dataSource.Substring(dataSource.IndexOf(':') + 1);
            }

            var parts = dataSource.Split('\\');
            var host = parts[0].Split(',')[0].Trim();
            var localHosts = new[] { ".", "(local)", "localhost", "127.0.0.1", "::1", Environment.MachineName };
            if (!localHosts.Contains(host, StringComparer.OrdinalIgnoreCase))
            {
                return false;
            }

            instanceName = parts.Length > 1 && !String.IsNullOrWhiteSpace(parts[1]) ? parts[1].Split(',')[0].Trim() : "MSSQLSERVER";
            return true;
        }
    }
}
