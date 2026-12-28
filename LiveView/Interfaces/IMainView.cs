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

        Label LblPassword { get; }

        GroupBox GbPrimaryLogon { get; }

        Button BtnLoginLogoutPrimary { get; }

        ListView LvUserEvents { get; }
    }
}
