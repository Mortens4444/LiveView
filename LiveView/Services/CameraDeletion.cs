using Database.Interfaces;
using Database.Models;
using Mtf.LanguageService;
using System;
using System.Collections.Generic;
using System.Linq;

namespace LiveView.Services
{
    public static class CameraDeletion
    {
        /// <returns>Why the cameras cannot be deleted, null when they can be.</returns>
        public static string GetObstacle(ICameraRepository cameraRepository, IEnumerable<Camera> cameras)
        {
            var cameraIds = cameras.Select(camera => camera.Id).ToList();
            if (cameraIds.Count == 0)
            {
                return null;
            }

            var names = cameraRepository.SelectCamerasWithSavedData(cameraIds).Select(camera => camera.CameraName).ToList();
            return names.Count == 0
                ? null
                : $"{Lng.Elem("These cameras cannot be deleted, because saved images or read license plates belong to them:")} {String.Join(", ", names)}";
        }
    }
}
