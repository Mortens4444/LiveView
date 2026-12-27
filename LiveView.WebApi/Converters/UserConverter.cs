using Database.Models;
using LiveView.Web.Services;
using LiveView.WebApi.Dto;

namespace LiveView.WebApi.Converters
{
    /// <summary>The password hash is only received, never sent.</summary>
    public class UserConverter : BaseConverter<User, UserDto>, IModelUpdater<User, UserDto>
    {
        public override UserDto ToDto(User model)
        {
            var dto = base.ToDto(model);
            if (dto != null)
            {
                dto.EncryptedPassword = null;
            }
            return dto!;
        }

        public void UpdateModel(UserDto dto, User model)
        {
            var username = model.EncryptedUsername;
            var password = model.EncryptedPassword;
            PropertyCopier.CopyMatchingProperties(dto, model);
            model.EncryptedUsername = String.IsNullOrEmpty(dto.EncryptedUsername) ? username : dto.EncryptedUsername;
            model.EncryptedPassword = String.IsNullOrEmpty(dto.EncryptedPassword) ? password : dto.EncryptedPassword;
        }
    }
}
