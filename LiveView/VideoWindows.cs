using Database.Interfaces;
using Database.Models;
using Database.Services;
using LiveView.Core.Dependencies;
using LiveView.Core.Services;
using LiveView.Forms;
using LiveView.Services;
using LiveView.Services.VideoServer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mtf.LanguageService;
using Mtf.LanguageService.Windows.Forms;
using Mtf.MessageBoxes;
using Mtf.Permissions.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Sockets;
using System.Windows.Forms;

namespace LiveView
{
    /// <summary>
    /// The windows of LiveView that show the 32-bit video control. LiveView.VideoControl.exe (32-bit) calls this, when LiveView runs as a 64-bit program.
    /// </summary>
    public static class VideoWindows
    {
        public const string Grid = "grid";
        public const string Synchron = "synchron";
        public const string Motion = "motion";

        /// <summary>Call on an STA thread. <paramref name="videoSources"/>: the video sources of the agents, which only LiveView knows.</summary>
        public static int Run(string window, int userId, IReadOnlyList<Dictionary<string, string>> videoSources)
        {
            Program.ExceptionHandler.CatchUnhandledExceptions();
#if DEBUG
            Program.ExceptionHandler.SetShowDebugInfo(AppConfig.GetBoolean(Database.Constants.ShowDebugInfo));
#endif
            ApplicationConfiguration.Initialize();
            if (!Program.TryInitializeDatabase())
            {
                return 1; // the in-memory storage of another process cannot be reached, the user was told why
            }

            LiveViewTranslator.Translate();
            var serviceProvider = ServiceProviderFactory.Create();
            foreach (var sources in videoSources ?? Array.Empty<Dictionary<string, string>>())
            {
                Globals.VideoCaptureSources.Add(new Socket(SocketType.Stream, ProtocolType.Tcp), sources);
            }

            var user = serviceProvider.GetRequiredService<IUserRepository>().SelectAll().FirstOrDefault(u => u.Id == userId);
            if (window == Motion)
            {
                if (user != null)
                {
                    serviceProvider.GetRequiredService<PermissionManager<User>>().Login(CreatePermissionUser(serviceProvider, user));
                }

                return WatchMotion(serviceProvider);
            }

            var form = window == Grid
                ? (Form)ActivatorUtilities.CreateInstance<AddGrid>(serviceProvider)
                : ActivatorUtilities.CreateInstance<SynchronView>(serviceProvider);
            if (user != null)
            {
                LogIn(serviceProvider, user, form);
            }

            Application.Run(form);
            return 0;
        }

        private static void LogIn(IServiceProvider serviceProvider, User user, Form form)
        {
            serviceProvider.GetRequiredService<PermissionManager<User>>().LoginWithForm(CreatePermissionUser(serviceProvider, user), form);
            Translator.Translate(form);
        }

        private static Mtf.Permissions.Models.User<User> CreatePermissionUser(IServiceProvider serviceProvider, User user)
        {
            var permissionUser = new Mtf.Permissions.Models.User<User> { Username = user.Username, Tag = user };
            new PermissionSetter(serviceProvider.GetRequiredService<PermissionSetterDependencies>()).SetGroups(permissionUser);
            return permissionUser;
        }

        private static int WatchMotion(IServiceProvider serviceProvider)
        {
            var logger = serviceProvider.GetRequiredService<ILogger<MotionPopup>>();
            var started = false;
            Application.Idle += (sender, e) =>
            {
                // On the message loop, so that the video control raises its events here.
                if (!started)
                {
                    started = true;
                    MotionWatching.Start(serviceProvider, logger, (camera, partner) => partner == null
                        ? ActivatorUtilities.CreateInstance<MotionPopup>(serviceProvider, camera)
                        : ActivatorUtilities.CreateInstance<MotionPopup>(serviceProvider, camera, partner),
                        (ex, description) => logger.LogError(ex, "{Description} failed.", description));
                }
            };
            Application.Run(new ApplicationContext());
            return 0;
        }
    }
}
