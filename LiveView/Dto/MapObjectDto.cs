using Database.Enums;
using Database.Models;
using System;
using System.Drawing;

namespace LiveView.Dto
{
    public class MapObjectDto : IDisposable
    {
        ~MapObjectDto()
        {
            Dispose(false);
        }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void Dispose(bool disposing)
        {
            Image?.Dispose();
        }

        public int Id { get; set; } = -1;

        public MapActionType ActionType { get; set; } = MapActionType.NoAction;

        public int ActionReferencedId { get; set; } = -1;

        public CameraFunctionType? FunctionId { get; set; }

        public string Comment { get; set; } = String.Empty;

        public Point Location { get; set; }

        public Size Size { get; set; }

        public Image Image { get; set; }

        /// <summary>Shows the live picture of the camera in place of the image.</summary>
        public bool ShowPicture { get; set; }

        /// <summary>The place on the 3D model, null when the object is on the picture of the map.</summary>
        public Map3DPoint? Position { get; set; }

        /// <summary>The place of an object on the 3D model of its map, null when it is on the picture.</summary>
        public static Map3DPoint? GetPosition(ActionObject mapObject)
        {
            return mapObject.PositionX is double x && mapObject.PositionY is double y && mapObject.PositionZ is double z ? new Map3DPoint(x, y, z) : (Map3DPoint?)null;
        }

        public static MapObjectDto FromModel(ActionObject mapObject)
        {
            return new MapObjectDto
            {
                Id = mapObject.Id,
                Image = Services.ImageConverter.ByteArrayToImage(mapObject.Image),
                Location = new Point(mapObject.X, mapObject.Y),
                Size = new Size(mapObject.Width, mapObject.Height),
                ActionType = mapObject.ActionType,
                ActionReferencedId = mapObject.ActionReferencedId,
                FunctionId = mapObject.FunctionId,
                ShowPicture = mapObject.ShowPicture,
                Position = GetPosition(mapObject),
                Comment = mapObject.Comment
            };
        }
    }
}
