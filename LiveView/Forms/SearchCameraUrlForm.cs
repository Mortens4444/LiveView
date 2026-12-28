using LiveView.Dto;
using LiveView.Interfaces;
using LiveView.Presenters;
using Mtf.LanguageService.Windows.Forms;
using System;
using System.Windows.Forms;

namespace LiveView.Forms
{
    public partial class SearchCameraUrlForm : BaseView, ISearchCameraUrlView
    {
        private SearchCameraUrlPresenter presenter;

        public ComboBox CbCameraUrls => cbCameraUrls;

        public ComboBox CbManufacturer => cbManufacturer;

        public ComboBox CbIpAddress => cbIpAddress;

        public TextBox TbUsername => tbUsername;

        public TextBox TbPassword => tbPassword;

        public NumericUpDown NudChannel => nudChannel;

        public NumericUpDown NudTimeout => nudTimeout;

        public NumericUpDown NudWidth => nudWidth;

        public NumericUpDown NudHeight => nudHeight;

        private readonly NetCamera camera;

        /// <param name="camera">The camera whose URL is searched; it gets the chosen URL with the manufacturer and the login data when the dialog result is OK.</param>
        public SearchCameraUrlForm(IServiceProvider serviceProvider, NetCamera camera) : base(serviceProvider, typeof(SearchCameraUrlPresenter))
        {
            this.camera = camera;
            InitializeComponent();
            Translator.Translate(this);
            lblTimeout.Text += " (ms)";
        }

        private void CbManufacturer_SelectedIndexChanged(object sender, EventArgs e)
        {
            presenter.GetCamerasByManufacturer();
        }

        private void BtnSearch_Click(object sender, EventArgs e)
        {
            presenter.Search();
        }

        private void BtnUse_Click(object sender, EventArgs e)
        {
            if (presenter.UseUrl(camera))
            {
                DialogResult = DialogResult.OK;
            }
        }

        private void BtnCopy_Click(object sender, EventArgs e)
        {
            presenter.CopyUrlToClipboard();
        }

        private void SearchCameraUrlForm_Shown(object sender, EventArgs e)
        {
            presenter = Presenter as SearchCameraUrlPresenter;
            presenter.Load();
            presenter.SetCamera(camera);
        }
    }
}
