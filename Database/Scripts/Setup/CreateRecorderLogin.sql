-- The LiveView.Recorder service runs as the virtual account NT SERVICE\LiveViewRecorder. When the service is installed on this computer
-- (the account exists), it gets a login and a user that may read and write the tables. Without the service nothing happens.
-- A SQL Server on another computer sees the service as the computer account (DOMAIN\COMPUTER$): that login is set up by hand.
IF SUSER_ID(N'NT SERVICE\LiveViewRecorder') IS NULL
BEGIN
    BEGIN TRY
        CREATE LOGIN [NT SERVICE\LiveViewRecorder] FROM WINDOWS;
    END TRY
    BEGIN CATCH
        -- The service is not installed: the account does not exist.
    END CATCH;
END;

IF SUSER_ID(N'NT SERVICE\LiveViewRecorder') IS NOT NULL AND USER_ID(N'NT SERVICE\LiveViewRecorder') IS NULL
BEGIN
    CREATE USER [NT SERVICE\LiveViewRecorder] FOR LOGIN [NT SERVICE\LiveViewRecorder];
END;

IF USER_ID(N'NT SERVICE\LiveViewRecorder') IS NOT NULL
BEGIN
    ALTER ROLE db_datareader ADD MEMBER [NT SERVICE\LiveViewRecorder];
    ALTER ROLE db_datawriter ADD MEMBER [NT SERVICE\LiveViewRecorder];
END;
