UPDATE Maps
SET 
    Name = @Name,
    Comment = @Comment,
    OriginalWidth = @OriginalWidth,
    OriginalHeight = @OriginalHeight,
    MapImage = @MapImage,
    ViewMode = @ViewMode
WHERE Id = @Id;