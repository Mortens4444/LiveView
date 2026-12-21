using Mtf.Cryptography.Interfaces;
using Mtf.Cryptography.SymmetricCiphers;
using System;
using System.Text;

namespace Database.Services.PasswordHashers
{
    public static class CipherFactory
    {
        public static ICipher CreateCipher(string keyConfigName, string ivConfigName)
        {
            var key = AppConfig.GetString(keyConfigName);
            var iv = AppConfig.GetString(ivConfigName);
            if (String.IsNullOrEmpty(key) || String.IsNullOrEmpty(iv))
            {
                return new NoCryptor();
            }
            // The fixed IV constructor is obsolete since Mtf.Cryptography 3.0.0 (no random IV, no MAC), but the passwords and names already in the
            // databases, the in-memory files and the configs were encrypted with it: it must stay until they are encrypted again with AesCipher(key).
#pragma warning disable CS0618 // Type or member is obsolete
            return new AesCipher(Encoding.ASCII.GetBytes(key), Encoding.ASCII.GetBytes(iv));
#pragma warning restore CS0618 // Type or member is obsolete
        }
    }
}
