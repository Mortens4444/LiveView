SELECT
    Id, Name, Comment, OriginalWidth, OriginalHeight, MapImage, ViewMode,
    CAST(CASE WHEN Model IS NULL THEN 0 ELSE 1 END AS BIT) AS HasModel
FROM Maps
WHERE Id = @Id;
