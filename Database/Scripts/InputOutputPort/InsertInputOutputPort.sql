INSERT INTO InputOutputPorts
	(DeviceId, PortNumber, Name, FriendlyName, Direction, State, MinTriggerTime, MaxCount)
VALUES
	(@DeviceId, @PortNumber, @Name, @FriendlyName, @Direction, @State, @MinTriggerTime, @MaxCount);
