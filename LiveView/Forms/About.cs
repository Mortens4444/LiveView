using LiveView.Presenters;
using Mtf.LanguageService.Windows.Forms;
using Mtf.Permissions.Attributes;
using Mtf.Permissions.Enums;
using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace LiveView.Forms
{
    public partial class About : BaseView
    {
        public About(IServiceProvider serviceProvider) : base(serviceProvider, typeof(BasePresenter))
        {
            InitializeComponent();
            canBeClosedAlways = true;

            lblProductName.Text = Application.ProductName;
            Translator.Translate(this);

            // After the translation: it would look for the version among the texts.
            lblVersion.Text = $"{lblVersion.Text}: {GetVersion(Application.ProductVersion)}";
        }

        /// <summary>The version is that of the installer; the commit follows it after a plus sign, only its first characters are shown.</summary>
        public static string GetVersion(string productVersion)
        {
            const int commitLength = 7;
            var parts = productVersion.Split('+');
            return parts.Length < 2 ? parts[0] : $"{parts[0]} ({parts[1].Substring(0, Math.Min(commitLength, parts[1].Length))})";
        }

        private void BtnOk_Click(object sender, EventArgs e)
        {
            Close();
        }

        [RequirePermission(GeneralPermissions.OpenLink)]
        private void EmailAddress_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            permissionManager.EnsurePermissions();
            Process.Start(String.Concat("mailto:", llEmailAddress.Text));
        }

        [RequirePermission(GeneralPermissions.OpenLink)]
        private void WebPage_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            permissionManager.EnsurePermissions();
            Process.Start(llWebPage.Text);
        }

        private void About_Load(object sender, EventArgs e)
        {
            pbLogo.BackColor = Color.WhiteSmoke;
        }
    }
}
