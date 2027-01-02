using Mtf.Controls;
using System;
using System.Windows.Forms;

namespace LiveView.Interfaces
{
    public interface IMainView : IView
    {
        MtfPictureBox PbMap { get; }

        /// <summary>Turns the pictures of the cameras on the map on and off.</summary>
        Button BtnCameraPictures { get; }

        ToolTip TtHint { get; }

        ToolStripStatusLabel TsslServerData { get; }

        ToolStripStatusLabel TsslJoystick { get; }

        ToolStripMenuItem TsmiPositioningMousePointer { get; }

        IntPtr GetHandle();

        void SetCursorPosition();

        void SetUptime(TimeSpan osUptime, TimeSpan appUptime);

        /// <param name="percentage">Negative if the database is not accessible.</param>
        void SetDatabaseUsage(int percentage);

        TextBox TbUsername { get; }

        PasswordBox TbPassword { get; }

        ListView LvUserEvents { get; }

        /// <summary>The login takes room only while nobody is logged in; after that there is only a "Logout" menu item. The empty lists are hidden too.</summary>
        /// <param name="username">The logged in user; null when nobody is logged in.</param>
        void ShowUsedParts(string username);
    }
}
