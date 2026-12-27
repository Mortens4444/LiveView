using Database.Services.PasswordHashers;
using Mtf.Extensions.Interfaces;
using System;

namespace Database.Models;

public class User : IHaveId<int>, Mtf.Database.Interfaces.IHasIdentifier<int>
{
    private string encryptedUsername;

    public int Id { get; set; }

    public string Username => UserPasswordHasher.UsernameDecrypt(encryptedUsername);

    public string EncryptedUsername
    {
        get => encryptedUsername;
        set => encryptedUsername = value;
    }

    public string EncryptedPassword { get; set; }

    public string FullName { get; set; }

    public string Address { get; set; }
    
    public string Email { get; set; }

    public string Phone { get; set; }
    
    public string LicensePlate { get; set; }
    
    public string Barcode { get; set; }
    
    public string OtherInformation { get; set; }
    
    public byte[] Image { get; set; }
    
    public int SecondaryLogonPriority { get; set; }

    public int NeededSecondaryLogonPriority { get; set; }

    public int LoginCredentialsId { get; set; }

    /// <summary>False: deleted, but its log entries are kept. It cannot log in and it is not among the users.</summary>
    public bool Active { get; set; } = true;

    /// <summary>For changing some of the fields without touching this object (it may be shown, or belong to the logged in user).</summary>
    public User Copy()
    {
        return (User)MemberwiseClone();
    }

    public override string ToString()
    {
        if (String.IsNullOrWhiteSpace(Username))
        {
            return $"User Id: {Id}";
        }

        return Username;
    }
}
