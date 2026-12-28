UPDATE ActionObjects SET
    ActionReferencedId = @ActionReferencedId,
    ActionType = @ActionType,
    FunctionId = @FunctionId,
    Comment = @Comment,
    Image = @Image,
    X = @X,
    Y = @Y,
    Width = @Width,
    Height = @Height,
    ShowPicture = @ShowPicture,
    PositionX = @PositionX,
    PositionY = @PositionY,
    PositionZ = @PositionZ
WHERE Id = @Id;