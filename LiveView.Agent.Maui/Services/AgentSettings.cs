namespace LiveView.Agent.Maui.Services
{
    /// <summary>
    /// The settings of the main page, remembered by the phone. The password is not among them, it is in the secure storage.
    /// </summary>
    public static class AgentSettings
    {
        /// <summary>
        /// Shows the remembered text in <paramref name="entry"/>, and remembers what is typed into it from now on.
        /// </summary>
        public static void Bind(Entry entry, string key)
        {
            entry.Text = Preferences.Default.Get(key, entry.Text);
            entry.TextChanged += (s, e) => Preferences.Default.Set(key, e.NewTextValue ?? String.Empty);
        }

        /// <summary>
        /// The identifier of the selected camera of the phone.
        /// </summary>
        public static string SelectedCamera
        {
            get => Preferences.Default.Get(nameof(SelectedCamera), String.Empty);
            set => Preferences.Default.Set(nameof(SelectedCamera), value);
        }

        /// <summary>
        /// The fingerprint of the certificate that the user accepted from the web server of a LiveView; empty when there is none yet.
        /// </summary>
        public static string GetServerCertificate(string serverHost)
        {
            return Preferences.Default.Get($"ServerCertificate {serverHost}", String.Empty);
        }

        public static void SetServerCertificate(string serverHost, string fingerprint)
        {
            Preferences.Default.Set($"ServerCertificate {serverHost}", fingerprint);
        }
    }
}
