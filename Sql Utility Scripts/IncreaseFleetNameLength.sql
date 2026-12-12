BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260914220142_IncreaseFleetNameLengthTo40'
)
BEGIN
    DECLARE @var nvarchar(max);
    SELECT @var = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Fleets]') AND [c].[name] = N'ShortName');
    IF @var IS NOT NULL EXEC(N'ALTER TABLE [Fleets] DROP CONSTRAINT ' + @var + ';');
    ALTER TABLE [Fleets] ALTER COLUMN [ShortName] nvarchar(40) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260914220142_IncreaseFleetNameLengthTo40'
)
BEGIN
    DECLARE @var1 nvarchar(max);
    SELECT @var1 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Fleets]') AND [c].[name] = N'NickName');
    IF @var1 IS NOT NULL EXEC(N'ALTER TABLE [Fleets] DROP CONSTRAINT ' + @var1 + ';');
    ALTER TABLE [Fleets] ALTER COLUMN [NickName] nvarchar(40) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260914220142_IncreaseFleetNameLengthTo40'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260914220142_IncreaseFleetNameLengthTo40', N'10.0.11');
END;

COMMIT;
GO

