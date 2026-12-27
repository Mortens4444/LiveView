using Database.Models;
using LiveView.Web.Services;
using LiveView.WebApi.Dto;

namespace LiveView.WebApi.Converters
{
    /// <summary>The password is only received, never sent.</summary>
    public class DatabaseServerConverter : BaseConverter<DatabaseServer, DatabaseServerDto>, IModelUpdater<DatabaseServer, DatabaseServerDto>
    {
        public override DatabaseServerDto ToDto(DatabaseServer model)
        {
            var dto = base.ToDto(model);
            if (dto != null)
            {
                dto.EncryptedPassword = null;
            }
            return dto!;
        }

        public void UpdateModel(DatabaseServerDto dto, DatabaseServer model)
        {
            var username = model.EncryptedUsername;
            var password = model.EncryptedPassword;
            PropertyCopier.CopyMatchingProperties(dto, model);
            model.EncryptedUsername = String.IsNullOrEmpty(dto.EncryptedUsername) ? username : dto.EncryptedUsername;
            model.EncryptedPassword = String.IsNullOrEmpty(dto.EncryptedPassword) ? password : dto.EncryptedPassword;
        }
    }
}
