namespace Database.Enums
{
    /// <summary>What a map shows.</summary>
    public enum MapViewMode : byte
    {
        /// <summary>The 3D model when the map has one, otherwise the picture.</summary>
        Automatic,
        Picture,
        Model
    }
}
