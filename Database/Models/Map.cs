using Database.Enums;
using Mtf.Extensions.Interfaces;

namespace Database.Models
{
    public class Map : IHaveId<int>, Mtf.Database.Interfaces.IHasIdentifier<int>
    {
        public int Id { get; set; }

        public string Name { get; set; }

        public string Comment { get; set; }

        public int OriginalWidth { get; set; }

        public int OriginalHeight { get; set; }

        public byte[] MapImage { get; set; }

        public MapViewMode ViewMode { get; set; }

        /// <summary>True when the map has a 3D model (glb). The model can be large, it is only read by <see cref="Interfaces.IMapRepository.SelectModel(int)"/>.</summary>
        public bool HasModel { get; set; }

        public override string ToString()
        {
            return Name;
        }
    }
}
