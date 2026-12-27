using Database.Models;
using Mtf.Permissions.Enums;
using System;

namespace LiveView.Core.Services
{
    public static class CameraPermissionChecker
    {
        /// <summary>
        /// Whether the user may view the camera. A camera with an invalid permission number (0, or one that Mtf.Permissions does not know) can be viewed
        /// by nobody, but it must not prevent the others from being listed.
        /// </summary>
        public static bool MayView(Mtf.Permissions.Models.User<User> user, Camera camera)
        {
            if (user == null || camera == null)
            {
                return false;
            }

            try
            {
                return user.HasCameraPermission(camera.PermissionCamera) == AccessResult.Allowed;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }
    }
}
