using Database.Models;
using Database.Services.PasswordHashers;
using LiveView.Web.Services;
using LiveView.WebApi.Dto;

namespace LiveView.WebApi.Converters
{
    /// <summary>The credentials of the video server and of its Windows are received as plain text and stored encrypted; they are never sent.</summary>
    public class VideoServerConverter : BaseConverter<VideoServer, VideoServerDto>, IModelUpdater<VideoServer, VideoServerDto>
    {
        public override VideoServerDto ToDto(VideoServer model)
        {
            var dto = base.ToDto(model);
            if (dto != null)
            {
                // The model decrypts them.
                dto.Username = null;
                dto.WinUser = null;
            }
            return dto!;
        }

        public override VideoServer ToModel(VideoServerDto dto)
        {
            var model = base.ToModel(dto);
            if (model != null)
            {
                SetCredentials(dto, model);
            }
            return model!;
        }

        public void UpdateModel(VideoServerDto dto, VideoServer model)
        {
            PropertyCopier.CopyMatchingProperties(dto, model);
            SetCredentials(dto, model);
        }

        private static void SetCredentials(VideoServerDto dto, VideoServer model)
        {
            if (!String.IsNullOrEmpty(dto.Username))
            {
                model.EncryptedUsername = VideoServerPasswordCryptor.UsernameEncrypt(dto.Username);
            }
            if (!String.IsNullOrEmpty(dto.Password))
            {
                model.EncryptedPassword = VideoServerPasswordCryptor.PasswordEncrypt(dto.Password);
            }
            if (!String.IsNullOrEmpty(dto.WinUser))
            {
                model.EncryptedWinUser = WindowsPasswordCryptor.UsernameEncrypt(dto.WinUser);
            }
            if (!String.IsNullOrEmpty(dto.WinPass))
            {
                model.EncryptedWinPass = WindowsPasswordCryptor.PasswordEncrypt(dto.WinPass);
            }
        }
    }
}
