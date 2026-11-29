SET NOCOUNT ON;
GO;
SET ANSI_NULLS ON;
GO;
SET QUOTED_IDENTIFIER ON;
GO;

IF NOT EXISTS (SELECT 1 FROM [sys].[schemas] WHERE [name] = N'DatabaseVerification')
  BEGIN
    EXECUTE [sys].[sp_executesql] N'CREATE SCHEMA [DatabaseVerification]'
  END
GO
