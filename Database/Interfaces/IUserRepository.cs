using Database.Models;
using Mtf.Database.Interfaces;
using System.Collections.ObjectModel;

namespace Database.Interfaces;

public interface IUserRepository : IRepository<User, int>
{
    User Login(string encryptedUsername, string encryptedPassword);

    User SecondaryLogin(string encryptedUsername, string encryptedPassword);

    /// <summary>
    /// The deleted users too, whose log entries are kept (<see cref="User.Active"/> is false): for showing the name in the log.
    /// SelectAll returns only the active ones.
    /// </summary>
    ReadOnlyCollection<User> SelectAllWithInactive();
}
