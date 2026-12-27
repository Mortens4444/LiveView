using Database.Interfaces;
using Database.Models;
using Mtf.Database;
using System.Collections.ObjectModel;

namespace Database.Repositories;

public sealed class UserRepository : BaseRepository<User, int>, IUserRepository
{
    public UserRepository() : base(Database.Services.DatabaseInitializer.ConnectionString) { }
    public long GetUserCount()
    {
        return ExecuteScalar<long>("User.SelectNumberOfUsers");
    }

    public ReadOnlyCollection<User> SelectAllWithInactive()
    {
        return Query("User.SelectAllUserWithInactive");
    }

    public User Login(string encryptedUsername, string encryptedPassword)
    {
        return QuerySingleOrDefault("User.LoginUser", new
        {
            EncryptedUsername = encryptedUsername,
            EncryptedPassword = encryptedPassword
        });
    }

    public User SecondaryLogin(string encryptedUsername, string encryptedPassword)
    {
        return ExecuteScalar<User>("User.LoginUser", new
        {
            EncryptedUsername = encryptedUsername,
            EncryptedPassword = encryptedPassword
        });
    }
}
