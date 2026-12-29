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
        /// The name of the selected camera of the phone.
        /// </summary>
        public static string SelectedCamera
        {
            get => Preferences.Default.Get(nameof(SelectedCamera), String.Empty);
            set => Preferences.Default.Set(nameof(SelectedCamera), value);
        }
    }
}
