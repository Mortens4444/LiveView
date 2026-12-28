using Database.Services;
using LiveView.Controls;
using LiveView.Interfaces;
using LiveView.Presenters;
using Mtf.Controls;
using Mtf.Extensions.Services;
using Mtf.LanguageService.Windows.Forms;
using Mtf.Permissions.Attributes;
using Mtf.Permissions.Enums;
using System;
using System.Windows.Forms;

namespace LiveView.Forms
{
    public partial class Profile : BaseView, IProfileView
    {
        private readonly Map3DView pictureModel;
        private ProfilePresenter presenter;

        public TextBox TbFullName => tbFullName;

        public TextBox TbAddress => tbAddress;

        public TextBox TbEmailAddress => tbEmailAddress;

        public TextBox TbTelephoneNumber => tbTelephoneNumber;

        public TextBox TbLicensePlate => tbLicensePlate;

        public TextBox TbOtherInformation => tbOtherInformation;

        public TextBox TbUsername => tbUsername;

        public PictureBox PbPicture => pbPicture;

        public IMap3DView PictureModel => pictureModel;

        public OpenFileDialog OpenFileDialog => openFileDialog;

        public PasswordBox TbCurrentPassword => tbCurrentPassword;

        public PasswordBox TbNewPassword => tbNewPassword;

        public Profile(IServiceProvider serviceProvider) : base(serviceProvider, typeof(ProfilePresenter))
        {
            InitializeComponent();
            tbCurrentPassword.ShowRealPasswordLength = AppConfig.GetBoolean(Database.Constants.ProtectPasswordLength);
            tbNewPassword.ShowRealPasswordLength = tbCurrentPassword.ShowRealPasswordLength;

            // Not made by the designer: it starts a browser when it has a model.
            pictureModel = new Map3DView { Anchor = pbPicture.Anchor, Bounds = pbPicture.Bounds, BorderStyle = BorderStyle.Fixed3D, Visible = false };
            gbPicture.Controls.Add(pictureModel);

            permissionManager.ApplyPermissionsOnControls(this);

            Translator.Translate(this);
        }

        [RequirePermission(UserManagementPermissions.Select)]
        private void Profile_Shown(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter = Presenter as ProfilePresenter;
            presenter.Load();
        }

        [RequirePermission(UserManagementPermissions.Update)]
        private void BtnSave_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.Save();
        }

        private void BtnClose_Click(object sender, EventArgs e)
        {
            presenter.CloseForm();
        }

        [RequirePermission(UserManagementPermissions.Update)]
        private void BtnSelectPicture_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.SelectProfilePicture();
        }
    }
}
