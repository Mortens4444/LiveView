using Mtf.LanguageService;
using Mtf.MessageBoxes;
using System;
#if !DEBUG
using Mtf.MessageBoxes.Exceptions;
#endif

namespace LiveView.Core.Services
{
    /// <summary>
    /// Shows an exception to the user: with its type and stack trace in a Debug build, only with its message in a Release build.
    /// The details are not shown in a Release build, so log the exception when they are needed.
    /// </summary>
    public static class ExceptionBox
    {
        public static void Show(Exception exception)
        {
#if DEBUG
            ErrorBox.Show(exception);
#else
            Show(Lng.Elem("General error"), exception);
#endif
        }

        public static void Show(string title, Exception exception)
        {
#if DEBUG
            ErrorBox.Show(title, exception);
#else
            ErrorBox.Show(title, exception.GetInnermostException().Message);
#endif
        }
    }
}
