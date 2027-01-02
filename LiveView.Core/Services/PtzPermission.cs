using Database.Enums;
using LiveView.Core.Enums.Network;
using Mtf.Permissions.Enums;
using System;
using System.Collections.Generic;

namespace LiveView.Core.Services
{
    /// <summary>
    /// Which permission a PTZ custom command of a camera needs: the same as its button on the Control Center.
    /// Only PTZ functions: the others (reboot, factory reset...) are never allowed by it.
    /// </summary>
    public static class PtzPermission
    {
        private static readonly Dictionary<NetworkCommand, CameraFunctionType> Functions = new Dictionary<NetworkCommand, CameraFunctionType>
        {
            { NetworkCommand.PanToEast, CameraFunctionType.PTZ_Right },
            { NetworkCommand.PanToWest, CameraFunctionType.PTZ_Left },
            { NetworkCommand.TiltToNorth, CameraFunctionType.PTZ_Up },
            { NetworkCommand.TiltToSouth, CameraFunctionType.PTZ_Down },
            { NetworkCommand.PanToEastAndTiltToNorth, CameraFunctionType.PTZ_Up_And_Right },
            { NetworkCommand.PanToWestAndTiltToNorth, CameraFunctionType.PTZ_Up_And_Left },
            { NetworkCommand.PanToEastAndTiltToSouth, CameraFunctionType.PTZ_Down_And_Right },
            { NetworkCommand.PanToWestAndTiltToSouth, CameraFunctionType.PTZ_Down_And_Left },
            { NetworkCommand.ZoomIn, CameraFunctionType.PTZ_Zoom_In },
            { NetworkCommand.ZoomOut, CameraFunctionType.PTZ_Zoom_Out },
            { NetworkCommand.MoveToPresetZero, CameraFunctionType.PTZ_Load_Preset_0 },
            { NetworkCommand.StopPanAndTilt, CameraFunctionType.PTZ_Stop },
            { NetworkCommand.StopZoom, CameraFunctionType.PTZ_Stop }
        };

        /// <summary>The custom command a <see cref="NetworkCommand"/> message stands for; false when it is not a PTZ command.</summary>
        public static bool TryGetFunction(string message, out CameraFunctionType function)
        {
            function = default;
            return Enum.TryParse(message, out NetworkCommand command) && Functions.TryGetValue(command, out function);
        }

        /// <param name="has">Whether the user has the permission.</param>
        public static bool MayUse(CameraFunctionType function, Func<CameraManagementPermissions, bool> has)
        {
            if (has == null)
            {
                throw new ArgumentNullException(nameof(has));
            }

            switch (function)
            {
                case CameraFunctionType.PTZ_Up:
                case CameraFunctionType.PTZ_Down:
                    return has(CameraManagementPermissions.Tilt);
                case CameraFunctionType.PTZ_Left:
                case CameraFunctionType.PTZ_Right:
                    return has(CameraManagementPermissions.Pan);
                case CameraFunctionType.PTZ_Up_And_Left:
                case CameraFunctionType.PTZ_Up_And_Right:
                case CameraFunctionType.PTZ_Down_And_Left:
                case CameraFunctionType.PTZ_Down_And_Right:
                    return has(CameraManagementPermissions.PanTilt);
                case CameraFunctionType.PTZ_Zoom_In:
                    return has(CameraManagementPermissions.ZoomIn);
                case CameraFunctionType.PTZ_Zoom_Out:
                    return has(CameraManagementPermissions.ZoomOut);
                case CameraFunctionType.PTZ_Stop:
                    // Whoever may start any of the moves may stop it.
                    return has(CameraManagementPermissions.Tilt) || has(CameraManagementPermissions.Pan)
                        || has(CameraManagementPermissions.ZoomIn) || has(CameraManagementPermissions.ZoomOut);
                case CameraFunctionType.PTZ_Go_To_Home:
                    return has(CameraManagementPermissions.Preset);
                default:
                    return function >= CameraFunctionType.PTZ_Load_Preset_0 && function <= CameraFunctionType.PTZ_Load_Preset_20
                        && has(CameraManagementPermissions.Preset);
            }
        }
    }
}
