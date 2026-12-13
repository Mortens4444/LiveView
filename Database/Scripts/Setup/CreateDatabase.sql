-- C:\Program Files\Microsoft SQL Server\MSSQL16.SQLEXPRESS\MSSQL\DATA

-- A database that SQL Server cannot open (its files were deleted, moved or damaged) is dropped, so it is created again below.
-- It is taken offline first, because DROP DATABASE does not delete the files of an offline database:
-- whatever remained of it stays on the disk. (If its files still exist, the CREATE DATABASE below fails and tells which file is in the way.)
IF EXISTS (SELECT * FROM sys.databases WHERE name = 'LiveView' AND state_desc IN ('RECOVERY_PENDING', 'SUSPECT'))
BEGIN
    ALTER DATABASE LiveView SET OFFLINE WITH ROLLBACK IMMEDIATE;
    DROP DATABASE LiveView;
END;

-- Starts small and grows when needed (up to the 10 GB limit of SQL Server Express), instead of reserving the whole size at once.
IF NOT EXISTS (SELECT * FROM sys.databases WHERE name = 'LiveView')
BEGIN
    CREATE DATABASE LiveView
    ON PRIMARY
    (
        NAME = LiveView_Data,
        FILENAME = 'C:\Program Files\Microsoft SQL Server\MSSQL16.SQLEXPRESS\MSSQL\DATA\LiveView.mdf',
--        FILENAME = 'C:\Databases\LiveView.mdf',
        SIZE = 64MB,
        MAXSIZE = 10GB,
        FILEGROWTH = 64MB
    )
    LOG ON
    (
        NAME = LiveView_Log,
        FILENAME = 'C:\Program Files\Microsoft SQL Server\MSSQL16.SQLEXPRESS\MSSQL\DATA\LiveView.ldf',
--        FILENAME = 'C:\Databases\LiveView.ldf',
        SIZE = 16MB,
        MAXSIZE = 500MB,
        FILEGROWTH = 16MB
    );

END;