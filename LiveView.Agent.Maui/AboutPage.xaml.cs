namespace LiveView.Agent.Maui
{
    public partial class AboutPage : ContentPage
    {
        private const string ViewerUrl = "https://github.com/Mortens4444/LiveView.Agent.Viewer";
        private const string LiveViewUrl = "https://github.com/Mortens4444/LiveView";

        public AboutPage()
        {
            InitializeComponent();
            nameLabel.Text = AppInfo.Current.Name;
            versionLabel.Text = $"Version {AppInfo.Current.VersionString}";
        }

        private async void ViewerButton_Clicked(object? sender, EventArgs e)
        {
            await OpenAsync(ViewerUrl);
        }

        private async void LiveViewButton_Clicked(object? sender, EventArgs e)
        {
            await OpenAsync(LiveViewUrl);
        }

        private async Task OpenAsync(string url)
        {
            try
            {
                await Launcher.Default.OpenAsync(url);
            }
            catch (Exception ex)
            {
                // E.g. there is no browser on the phone.
                await DisplayAlertAsync("Error", $"{url} cannot be opened: {ex.Message}", "OK");
            }
        }
    }
}
