using Database.Interfaces;
using Database.Models;
using Database.Services.PasswordHashers;
using LiveView.Forms;
using LiveView.Interfaces;
using LiveView.Models.Dependencies;
using LiveView.Presenters;
using Microsoft.Extensions.Logging;
using Mtf.Controls;
using Mtf.Permissions.Services;
using NSubstitute;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace LiveView.Tests.Presenters
{
    [TestFixture]
    [Apartment(ApartmentState.STA)]
    public class ProfilePresenterTests
    {
        private const int UserId = 7;
        private const string OldPassword = "old password";
        private const string NewPassword = "new password";
        private const string NewFullName = "New Name";

        private readonly List<IDisposable> controls = new List<IDisposable>();
        private User user;
        private IUserRepository userRepository;
        private IProfileView view;
        private ProfilePresenter presenter;

        [SetUp]
        public void SetUp()
        {
            user = new User { Id = UserId, FullName = "Old Name", EncryptedPassword = UserPasswordHasher.Hash(OldPassword) };
            userRepository = Substitute.For<IUserRepository>();
            userRepository.Select(UserId).Returns(user);

            var generalOptionsRepository = Substitute.For<IGeneralOptionsRepository>();
            generalOptionsRepository.SelectAll().Returns(new ReadOnlyCollection<GeneralOption>(new List<GeneralOption>()));

            var permissionManager = new PermissionManager<User>();
            permissionManager.Login(new Mtf.Permissions.Models.User<User> { Tag = user });

            view = CreateView();
            presenter = new ProfilePresenter(new ProfilePresenterDependencies(permissionManager, generalOptionsRepository, userRepository, Substitute.For<ILogger<Profile>>()));
            presenter.SetView(view);
            presenter.Load();
            view.TbFullName.Text = NewFullName;
        }

        [TearDown]
        public void TearDown()
        {
            controls.ForEach(control => control.Dispose());
            controls.Clear();
        }

        [Test]
        public void SaveWithoutNewPasswordKeepsThePassword()
        {
            presenter.Save();

            AssertSavedWithPassword(OldPassword);
        }

        [Test]
        public void SaveWithNewPasswordChangesThePassword()
        {
            view.TbCurrentPassword.Password = OldPassword;
            view.TbNewPassword.Password = NewPassword;

            presenter.Save();

            AssertSavedWithPassword(NewPassword);
        }

        [Test]
        public void SaveWithWrongCurrentPasswordChangesNothing()
        {
            view.TbCurrentPassword.Password = "wrong password";
            view.TbNewPassword.Password = NewPassword;

            presenter.Save();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(user.EncryptedPassword, Is.EqualTo(UserPasswordHasher.Hash(OldPassword)));
                Assert.That(user.FullName, Is.Not.EqualTo(NewFullName));
            }
            userRepository.DidNotReceive().Update(Arg.Any<User>());
            view.Received(1).ShowError(Arg.Any<string>(), Arg.Any<string>());
            view.DidNotReceive().Close();
        }

        [Test]
        public void ThePictureOfTheProfileCanBeA3DModel()
        {
            var folder = Directory.CreateTempSubdirectory();
            try
            {
                var modelFile = Path.Combine(folder.FullName, "face.glb");
                var content = "glTF and the rest"u8.ToArray();
                File.WriteAllBytes(modelFile, content);

                presenter.LoadProfilePicture(modelFile);
                presenter.Save();

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(user.Image, Is.EqualTo(content));
                    Assert.That(view.PictureModel.Visible, Is.True);
                    Assert.That(view.PbPicture.Visible, Is.False);
                }

                // It is shown again, and an image can replace it.
                presenter.Load();
                view.PictureModel.Received(2).ShowModel(Arg.Is<byte[]>(shown => shown != null && shown.SequenceEqual(content)), false);

                var imageFile = Path.Combine(folder.FullName, "face.png");
                using (var image = new Bitmap(2, 2))
                {
                    image.Save(imageFile);
                }

                presenter.LoadProfilePicture(imageFile);
                presenter.Save();
                view.PbPicture.Image.Dispose();

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(user.Image.AsSpan(1, 3).SequenceEqual("PNG"u8), Is.True);
                    Assert.That(view.PictureModel.Visible, Is.False);
                }
            }
            finally
            {
                folder.Delete(true);
            }
        }

        [Test]
        public void AnotherFileIsNotA3DModel()
        {
            var fileName = Path.ChangeExtension(Path.GetTempFileName(), ".glb");
            File.WriteAllText(fileName, "text");
            try
            {
                presenter.LoadProfilePicture(fileName);
            }
            finally
            {
                File.Delete(fileName);
            }

            view.Received(1).ShowError(Arg.Any<string>(), Arg.Any<string>());
            view.PictureModel.DidNotReceive().ShowModel(Arg.Any<byte[]>(), Arg.Any<bool>());
        }

        private void AssertSavedWithPassword(string password)
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(user.EncryptedPassword, Is.EqualTo(UserPasswordHasher.Hash(password)));
                Assert.That(user.FullName, Is.EqualTo(NewFullName));
            }
            userRepository.Received(1).Update(user);
            view.Received(1).Close();
        }

        /// <summary>A view with real controls, but without a window.</summary>
        private IProfileView CreateView()
        {
            var result = Substitute.For<IProfileView>();
            result.TbFullName.Returns(Create<TextBox>());
            result.TbAddress.Returns(Create<TextBox>());
            result.TbEmailAddress.Returns(Create<TextBox>());
            result.TbTelephoneNumber.Returns(Create<TextBox>());
            result.TbLicensePlate.Returns(Create<TextBox>());
            result.TbOtherInformation.Returns(Create<TextBox>());
            result.TbUsername.Returns(Create<TextBox>());
            result.TbCurrentPassword.Returns(Create<PasswordBox>());
            result.TbNewPassword.Returns(Create<PasswordBox>());
            result.PbPicture.Returns(Create<PictureBox>());
            result.PictureModel.Returns(Substitute.For<IMap3DView>());
            return result;
        }

        private T Create<T>() where T : Control, new()
        {
            var control = new T();
            controls.Add(control);
            return control;
        }
    }
}