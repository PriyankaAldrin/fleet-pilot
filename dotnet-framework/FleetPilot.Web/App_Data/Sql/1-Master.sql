IF OBJECT_ID(N'[panel].[__EFMigrationsHistory]') IS NULL
BEGIN
    IF SCHEMA_ID(N'panel') IS NULL EXEC(N'CREATE SCHEMA [panel];');
    CREATE TABLE [panel].[__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [panel].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270101042932_InitialCreate'
)
BEGIN
    IF SCHEMA_ID(N'panel') IS NULL EXEC(N'CREATE SCHEMA [panel];');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [panel].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270101042932_InitialCreate'
)
BEGIN
    CREATE TABLE [panel].[Clients] (
        [Id] int NOT NULL IDENTITY,
        [Code] nvarchar(40) NOT NULL,
        [Name] nvarchar(150) NOT NULL,
        [TimeZone] nvarchar(100) NOT NULL,
        [ConnectionStringEncrypted] nvarchar(4000) NOT NULL,
        [ApiKeyHash] nvarchar(64) NULL,
        [ApiKeyCreatedAt] datetime2 NULL,
        [TablesReadyAt] datetime2 NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_Clients] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [panel].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270101042932_InitialCreate'
)
BEGIN
    CREATE TABLE [panel].[PanelUsers] (
        [Id] int NOT NULL IDENTITY,
        [Name] nvarchar(150) NOT NULL,
        [Email] nvarchar(256) NOT NULL,
        [PasswordHash] nvarchar(100) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_PanelUsers] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [panel].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270101042932_InitialCreate'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Clients_ApiKeyHash] ON [panel].[Clients] ([ApiKeyHash]) WHERE [ApiKeyHash] IS NOT NULL');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [panel].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270101042932_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Clients_Code] ON [panel].[Clients] ([Code]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [panel].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270101042932_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_PanelUsers_Email] ON [panel].[PanelUsers] ([Email]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [panel].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270101042932_InitialCreate'
)
BEGIN
    INSERT INTO [panel].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20270101042932_InitialCreate', N'8.0.11');
END;
GO

COMMIT;
GO


-- .NET Framework site: which of the client's own tables to use (JSON), or NULL for none.
IF COL_LENGTH(N'panel.Clients', N'ExistingTables') IS NULL ALTER TABLE [panel].[Clients] ADD [ExistingTables] nvarchar(max) NULL;
GO
