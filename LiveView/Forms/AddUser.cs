using Database.Models;
using Database.Services;
using Database.Services.PasswordHashers;
using LiveView.Interfaces;
using LiveView.Presenters;
using Mtf.LanguageService;
using Mtf.LanguageService.Windows.Forms;
using Mtf.Permissions.Attributes;
using Mtf.Permissions.Enums;
using System;

namespace LiveView.Forms
{
    public partial class AddUser : BaseView, IAddUserView
    {
        private readonly User user;
        private readonly Group parentGroup;
        private AddUserPresenter presenter;

        public AddUser(IServiceProvider serviceProvider, Group parentGroup, User user = null) : base(serviceProvider, typeof(AddUserPresenter))
        {
            InitializeComponent();
            tbPassword.ShowRealPasswordLength = AppConfig.GetBoolean(Database.Constants.ProtectPasswordLength);
            this.user = user;
            this.parentGroup = parentGroup;

            permissionManager.ApplyPermissionsOnControls(this);

            if (user != null)
            {
                Text = Lng.Elem("Modify user");
                btnAddOrModify.Text = "Modify";
            }
            Translator.Translate(this);
        }

        [RequireAnyPermission(UserManagementPermissions.Create | UserManagementPermissions.Update)]
        private void BtnAddOrModify_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.CreateUserInGroup(parentGroup);
        }

        private void BtnClose_Click(object sender, EventArgs e)
        {
            presenter.CloseForm();
        }

        [RequirePermission(UserManagementPermissions.Select)]
        private void AddUser_Shown(object sender, EventArgs e)
        {
            presenter = Presenter as AddUserPresenter;
            permissionManager.EnsurePermissions();
            presenter.LoadData(user);
        }

        public User GetUser()
        {
            // The update writes every field of the user, but only some of them are on this form: the others are kept.
            var result = user?.Copy() ?? new User();
            result.EncryptedUsername = UserPasswordHasher.UsernameEncrypt(tbUsername.Text);
            if (!String.IsNullOrEmpty(tbPassword.Password))
            {
                result.EncryptedPassword = UserPasswordHasher.Hash(tbPassword.Password);
            }

            result.Email = tbEmail.Text;
            result.NeededSecondaryLogonPriority = (int)nudNeededSecondaryLogonPriority.Value;
            result.SecondaryLogonPriority = (int)nudSecondaryLogonPriority.Value;
            return result;
        }

        public void LoadData(User user)
        {
            if (user == null)
            {
                return;
            }

            tbUsername.Text = user.Username;
            //tbPassword.Password = user.Password; // It's hashed
            tbEmail.Text = user.Email;
            chkLoginSupervisorsRequiredPriority.Checked = user.NeededSecondaryLogonPriority == 0;
            nudNeededSecondaryLogonPriority.Value = user.NeededSecondaryLogonPriority;

            chkLoginSupervisingPriority.Checked = user.SecondaryLogonPriority == 0;
            nudSecondaryLogonPriority.Value = user.SecondaryLogonPriority;
        }
    }
}
