using System.Windows.Forms;

namespace CameraForms.Extensions
{
    public static class FormExtensions
    {
        /// <summary>
        /// Hides a window that is being closed, because it may wait for its camera (the last PTZ command, the end of the stream) for seconds.
        /// The camera windows in the grid of a Sequence are not hidden one by one, they disappear together with their parent.
        /// </summary>
        public static void HideWhileClosing(this Form form)
        {
            if (form != null && form.MdiParent == null)
            {
                form.Hide();
            }
        }

        public static void Exit(this Form form)
        {
            try
            {
                form?.Close();
            }
            catch { }
            Application.Exit();
        }
    }
}
