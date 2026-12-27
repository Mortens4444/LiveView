-- The log entries refer to the user: a user who has any becomes inactive (cannot log in, is not listed), so the log still shows who did what.
-- User 1 is never removed either: the general options belong to it, they would be deleted with it.
IF @Id = 1
    OR EXISTS (SELECT 1 FROM Logs WHERE UserId = @Id)
    OR EXISTS (SELECT 1 FROM InputOutputPortLogs WHERE UserId = @Id)
BEGIN
    UPDATE Users SET Active = 0 WHERE Id = @Id;
END
ELSE
BEGIN
    DELETE FROM Users WHERE Id = @Id;
END;