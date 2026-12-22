using Database.Enums;
using Database.Interfaces;
using Database.Repositories;
using Database.Repositories.InMemory;
using Database.Services;
using System;
using System.Security.Cryptography;

namespace LiveView.Core.Services.Net
{
    /// <summary>
    /// The password of the camera image streams: an agent sends the picture of its cameras (ImageCaptureServer) only to a
    /// client that knows it (MyVideoCaptureClient). The password itself does not go over the network.
    /// </summary>
    /// <remarks>
    /// It is the CameraStreamPassword general option, so LiveView, its camera windows and the Windows agents that use the
    /// same database share it without any setup. LiveView makes it at random when it starts and finds none (in in-memory
    /// mode it is saved with the other settings, where the camera windows started by LiveView read it). An agent reads it
    /// when it starts: restart the agents after changing it. An agent that cannot reach the database (and the MAUI agent on
    /// a phone) gets it typed in: LiveView.Agent.CameraStreamPassword in its configuration, or the password field of the app.
    /// </remarks>
    public static class CameraStreamPassword
    {
        /// <summary>
        /// Letters and digits that cannot be mistaken for each other (no 0/O, 1/I/L): the password is typed in on phones.
        /// </summary>
        private const string Characters = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
        private const int GroupCount = 4;
        private const int GroupLength = 4;

        /// <summary>
        /// The shortest password accepted in the General options.
        /// </summary>
        public const int MinLength = 8;

        /// <summary>
        /// Returns the stored password, and stores a new random one first if there is none yet.
        /// </summary>
        /// <exception cref="InvalidOperationException">
        /// There is none, and this process cannot store one where the others would find it (a camera window started by LiveView
        /// in in-memory mode), or storing failed.
        /// </exception>
        public static string Get()
        {
            var password = Read();
            if (!String.IsNullOrEmpty(password))
            {
                return password;
            }

            if (DatabaseInitializer.IsReadOnlyStorage)
            {
                // A password made up here would be known by this process only.
                throw new InvalidOperationException("There is no camera stream password yet: restart LiveView, it makes one when it starts.");
            }

            try
            {
                CreateRepository().Set(Setting.CameraStreamPassword, Create());
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                // Another program (an agent, or LiveView) may have stored one at the same moment: it is read back below.
            }

            // Read back what is stored, so that two programs that made one at the same moment use the same.
            password = Read();
            if (String.IsNullOrEmpty(password))
            {
                throw new InvalidOperationException("The camera stream password could not be stored in the general options.");
            }
            return password;
        }

        public static void Set(string password)
        {
            if (String.IsNullOrWhiteSpace(password) || password.Trim().Length < MinLength)
            {
                throw new ArgumentException($"The camera stream password must be at least {MinLength} characters long.", nameof(password));
            }

            CreateRepository().Set(Setting.CameraStreamPassword, password.Trim());
        }

        /// <summary>
        /// 16 characters out of 31 (about 79 bits) in groups of four, e.g. "K7QM-2RXW-9HCT-PB4E".
        /// </summary>
        public static string Create()
        {
            var groups = new string[GroupCount];
            for (var i = 0; i < groups.Length; i++)
            {
                groups[i] = RandomNumberGenerator.GetString(Characters, GroupLength);
            }
            return String.Join("-", groups);
        }

        private static string Read()
        {
            return CreateRepository().Get(Setting.CameraStreamPassword, String.Empty);
        }

        /// <summary>
        /// A new repository every time: it caches the options, and another program may have changed them.
        /// </summary>
        private static IGeneralOptionsRepository CreateRepository()
        {
            return DatabaseInitializer.IsInMemoryStorage ? new InMemoryGeneralOptionsRepository() : new GeneralOptionsRepository();
        }
    }
}
