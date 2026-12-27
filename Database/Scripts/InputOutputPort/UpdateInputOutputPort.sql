UPDATE InputOutputPorts SET
    DeviceId = @DeviceId,
    PortNumber = @PortNumber,
    Name = @Name,
    FriendlyName = @FriendlyName,
    Direction = @Direction,
    State = @State,
    MinTriggerTime = @MinTriggerTime,
    MaxCount = @MaxCount
WHERE Id = @Id;