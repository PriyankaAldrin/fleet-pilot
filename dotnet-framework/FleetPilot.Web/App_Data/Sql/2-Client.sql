IF OBJECT_ID(N'[fleetpilot].[__EFMigrationsHistory]') IS NULL
BEGIN
    IF SCHEMA_ID(N'fleetpilot') IS NULL EXEC(N'CREATE SCHEMA [fleetpilot];');
    CREATE TABLE [fleetpilot].[__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [fleetpilot].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270101042930_InitialCreate'
)
BEGIN
    IF SCHEMA_ID(N'fleetpilot') IS NULL EXEC(N'CREATE SCHEMA [fleetpilot];');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [fleetpilot].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270101042930_InitialCreate'
)
BEGIN
    CREATE TABLE [fleetpilot].[AuditLogs] (
        [Id] bigint NOT NULL IDENTITY,
        [UserId] int NULL,
        [UserEmail] nvarchar(256) NULL,
        [Action] nvarchar(20) NOT NULL,
        [EntityType] nvarchar(50) NOT NULL,
        [EntityId] nvarchar(50) NOT NULL,
        [Changes] nvarchar(max) NULL,
        [Timestamp] datetime2 NOT NULL,
        CONSTRAINT [PK_AuditLogs] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [fleetpilot].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270101042930_InitialCreate'
)
BEGIN
    CREATE TABLE [fleetpilot].[Users] (
        [Id] int NOT NULL IDENTITY,
        [Name] nvarchar(150) NOT NULL,
        [Email] nvarchar(256) NOT NULL,
        [Phone] nvarchar(30) NULL,
        [PasswordHash] nvarchar(100) NOT NULL,
        [Role] nvarchar(20) NOT NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NULL,
        [IsDeleted] bit NOT NULL,
        [DeletedAt] datetime2 NULL,
        CONSTRAINT [PK_Users] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [fleetpilot].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270101042930_InitialCreate'
)
BEGIN
    CREATE TABLE [fleetpilot].[Vehicles] (
        [Id] int NOT NULL IDENTITY,
        [PlateNo] nvarchar(20) NOT NULL,
        [Make] nvarchar(50) NOT NULL,
        [Model] nvarchar(50) NOT NULL,
        [Year] int NOT NULL,
        [Color] nvarchar(30) NULL,
        [CurrentOdometer] int NOT NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NULL,
        [IsDeleted] bit NOT NULL,
        [DeletedAt] datetime2 NULL,
        CONSTRAINT [PK_Vehicles] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [fleetpilot].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270101042930_InitialCreate'
)
BEGIN
    CREATE TABLE [fleetpilot].[Drivers] (
        [UserId] int NOT NULL,
        [LicenseNo] nvarchar(50) NOT NULL,
        [LicenseExpiry] date NULL,
        [DispatchCode] nvarchar(50) NULL,
        CONSTRAINT [PK_Drivers] PRIMARY KEY ([UserId]),
        CONSTRAINT [FK_Drivers_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [fleetpilot].[Users] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [fleetpilot].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270101042930_InitialCreate'
)
BEGIN
    CREATE TABLE [fleetpilot].[RefreshTokens] (
        [Id] int NOT NULL IDENTITY,
        [UserId] int NOT NULL,
        [TokenHash] nvarchar(128) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [ExpiresAt] datetime2 NOT NULL,
        [RevokedAt] datetime2 NULL,
        [ReplacedByTokenId] int NULL,
        CONSTRAINT [PK_RefreshTokens] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_RefreshTokens_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [fleetpilot].[Users] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [fleetpilot].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270101042930_InitialCreate'
)
BEGIN
    CREATE TABLE [fleetpilot].[Shifts] (
        [Id] int NOT NULL IDENTITY,
        [ClientId] uniqueidentifier NOT NULL,
        [DriverId] int NOT NULL,
        [VehicleId] int NOT NULL,
        [StartTime] datetime2 NOT NULL,
        [EndTime] datetime2 NULL,
        [StartKm] int NOT NULL,
        [EndKm] int NULL,
        [StartPhotoUrl] nvarchar(500) NULL,
        [EndPhotoUrl] nvarchar(500) NULL,
        [StartKmOcr] int NULL,
        [EndKmOcr] int NULL,
        [StartKmServerOcr] int NULL,
        [EndKmServerOcr] int NULL,
        [OcrConfidence] float NULL,
        [KmManuallyEdited] bit NOT NULL,
        [StartLatitude] float NULL,
        [StartLongitude] float NULL,
        [EndLatitude] float NULL,
        [EndLongitude] float NULL,
        [RecordedOffline] bit NOT NULL,
        [Status] nvarchar(20) NOT NULL,
        [Notes] nvarchar(1000) NULL,
        [IsFlagged] bit NOT NULL,
        [FlagReasons] nvarchar(1000) NULL,
        [ReviewedAt] datetime2 NULL,
        [ReviewedByUserId] int NULL,
        [ReviewNotes] nvarchar(1000) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NULL,
        CONSTRAINT [PK_Shifts] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Shifts_Drivers_DriverId] FOREIGN KEY ([DriverId]) REFERENCES [fleetpilot].[Drivers] ([UserId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Shifts_Vehicles_VehicleId] FOREIGN KEY ([VehicleId]) REFERENCES [fleetpilot].[Vehicles] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [fleetpilot].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270101042930_InitialCreate'
)
BEGIN
    CREATE TABLE [fleetpilot].[Bookings] (
        [Id] int NOT NULL IDENTITY,
        [Reference] nvarchar(50) NOT NULL,
        [DriverId] int NOT NULL,
        [PickupTime] datetime2 NOT NULL,
        [PickupLocation] nvarchar(500) NOT NULL,
        [DropoffLocation] nvarchar(500) NULL,
        [PassengerName] nvarchar(150) NULL,
        [PassengerPhone] nvarchar(30) NULL,
        [Passengers] int NULL,
        [Notes] nvarchar(1000) NULL,
        [Status] nvarchar(20) NOT NULL,
        [AssignedAt] datetime2 NOT NULL,
        [AcceptedAt] datetime2 NULL,
        [CompletedAt] datetime2 NULL,
        [CancelledAt] datetime2 NULL,
        [ShiftId] int NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_Bookings] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Bookings_Drivers_DriverId] FOREIGN KEY ([DriverId]) REFERENCES [fleetpilot].[Drivers] ([UserId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Bookings_Shifts_ShiftId] FOREIGN KEY ([ShiftId]) REFERENCES [fleetpilot].[Shifts] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [fleetpilot].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270101042930_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AuditLogs_EntityType_EntityId] ON [fleetpilot].[AuditLogs] ([EntityType], [EntityId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [fleetpilot].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270101042930_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AuditLogs_Timestamp] ON [fleetpilot].[AuditLogs] ([Timestamp]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [fleetpilot].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270101042930_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Bookings_DriverId_Status] ON [fleetpilot].[Bookings] ([DriverId], [Status]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [fleetpilot].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270101042930_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Bookings_Reference] ON [fleetpilot].[Bookings] ([Reference]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [fleetpilot].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270101042930_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Bookings_ShiftId] ON [fleetpilot].[Bookings] ([ShiftId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [fleetpilot].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270101042930_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Bookings_UpdatedAt] ON [fleetpilot].[Bookings] ([UpdatedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [fleetpilot].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270101042930_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Drivers_DispatchCode] ON [fleetpilot].[Drivers] ([DispatchCode]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [fleetpilot].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270101042930_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_RefreshTokens_TokenHash] ON [fleetpilot].[RefreshTokens] ([TokenHash]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [fleetpilot].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270101042930_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_RefreshTokens_UserId] ON [fleetpilot].[RefreshTokens] ([UserId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [fleetpilot].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270101042930_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Shifts_ClientId] ON [fleetpilot].[Shifts] ([ClientId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [fleetpilot].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270101042930_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Shifts_DriverId_StartTime] ON [fleetpilot].[Shifts] ([DriverId], [StartTime]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [fleetpilot].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270101042930_InitialCreate'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Shifts_OneActivePerDriver] ON [fleetpilot].[Shifts] ([DriverId]) WHERE [Status] = ''Active''');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [fleetpilot].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270101042930_InitialCreate'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Shifts_OneActivePerVehicle] ON [fleetpilot].[Shifts] ([VehicleId]) WHERE [Status] = ''Active''');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [fleetpilot].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270101042930_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Shifts_VehicleId_StartTime] ON [fleetpilot].[Shifts] ([VehicleId], [StartTime]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [fleetpilot].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270101042930_InitialCreate'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Users_Email] ON [fleetpilot].[Users] ([Email]) WHERE [IsDeleted] = 0');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [fleetpilot].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270101042930_InitialCreate'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Vehicles_PlateNo] ON [fleetpilot].[Vehicles] ([PlateNo]) WHERE [IsDeleted] = 0');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [fleetpilot].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270101042930_InitialCreate'
)
BEGIN
    INSERT INTO [fleetpilot].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20270101042930_InitialCreate', N'8.0.11');
END;
GO

COMMIT;
GO


-- .NET Framework site: the id of the same driver, vehicle or time record in the client's own tables.
IF COL_LENGTH(N'fleetpilot.Drivers', N'ExternalId') IS NULL ALTER TABLE [fleetpilot].[Drivers] ADD [ExternalId] bigint NULL;
IF COL_LENGTH(N'fleetpilot.Vehicles', N'ExternalId') IS NULL ALTER TABLE [fleetpilot].[Vehicles] ADD [ExternalId] bigint NULL;
-- Plates in the client's own table can be longer than the 20 characters an admin may type.
IF COL_LENGTH(N'fleetpilot.Vehicles', N'PlateNo') < 100 ALTER TABLE [fleetpilot].[Vehicles] ALTER COLUMN [PlateNo] nvarchar(50) NOT NULL;
IF COL_LENGTH(N'fleetpilot.Shifts', N'ExternalId') IS NULL ALTER TABLE [fleetpilot].[Shifts] ADD [ExternalId] bigint NULL;
GO

IF NOT EXISTS (SELECT * FROM sys.indexes WHERE name = N'IX_Drivers_ExternalId' AND object_id = OBJECT_ID(N'fleetpilot.Drivers'))
    EXEC(N'CREATE UNIQUE INDEX [IX_Drivers_ExternalId] ON [fleetpilot].[Drivers] ([ExternalId]) WHERE [ExternalId] IS NOT NULL');
IF NOT EXISTS (SELECT * FROM sys.indexes WHERE name = N'IX_Vehicles_ExternalId' AND object_id = OBJECT_ID(N'fleetpilot.Vehicles'))
    EXEC(N'CREATE UNIQUE INDEX [IX_Vehicles_ExternalId] ON [fleetpilot].[Vehicles] ([ExternalId]) WHERE [ExternalId] IS NOT NULL');
GO
