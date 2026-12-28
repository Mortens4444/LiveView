using LiveView.Services;

namespace LiveView.Dto
{
    /// <summary>An object of the map on its 3D model.</summary>
    public class Map3DObject
    {
        /// <summary>Identifies the object in the events of the view.</summary>
        public string Id { get; set; }

        public Map3DPoint Position { get; set; }

        public int Width { get; set; }

        public int Height { get; set; }

        public string Comment { get; set; }

        /// <summary>The image of the object (PNG, JPEG...), null when it has none.</summary>
        public byte[] Image { get; set; }

        /// <summary>The live picture of its camera, shown in place of the image; null when it is not shown. The view does not dispose it.</summary>
        public CameraPictureSource Picture { get; set; }
    }
}
