using CameraForms.Dto;
using Database.Enums;
using Database.Interfaces;
using Database.Models;
using System;
using System.Drawing;

namespace CameraForms.Extensions
{
    public static class PersonalOptionsRepositoryExtensions
    {
        /// <summary>The name of a full screen camera; in a cell of a grid the address, as it is set in the personal options.</summary>
        public static string GetOsdText(this IPersonalOptionsRepository personalOptionsRepository, long userId, string address, Camera camera, GridCamera gridCamera)
        {
            return gridCamera?.CameraId == null && !String.IsNullOrWhiteSpace(camera?.CameraName) ? camera.CameraName : personalOptionsRepository.GetCameraName(userId, address);
        }

        public static OsdSettings GetOsdSettings(this IPersonalOptionsRepository personalOptionsRepository, long userId)
        {
            return new OsdSettings
            {
                LargeFontSize = personalOptionsRepository.Get(Setting.CameraLargeFontSize, userId, 30),
                SmallFontSize = personalOptionsRepository.Get(Setting.CameraSmallFontSize, userId, 15),
                FontName = personalOptionsRepository.Get(Setting.CameraFont, userId, "Arial"),
                FontColor = Color.FromArgb(personalOptionsRepository.Get(Setting.CameraFontColor, userId, Color.White.ToArgb())),
                ShadowColor = Color.FromArgb(personalOptionsRepository.Get(Setting.CameraFontShadowColor, userId, Color.Black.ToArgb()))
            };
        }
    }
}
