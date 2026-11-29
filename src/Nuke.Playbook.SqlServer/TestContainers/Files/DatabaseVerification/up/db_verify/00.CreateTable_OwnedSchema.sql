SET NOCOUNT ON;
GO;
SET ANSI_NULLS ON;
GO;
SET QUOTED_IDENTIFIER ON;
GO;

IF NOT EXISTS (SELECT 1 FROM [sys].[objects] WHERE [object_id] = OBJECT_ID(N'[DatabaseVerification].[OwnedSchema]') AND [type] IN (N'U'))
BEGIN
    CREATE TABLE [DatabaseVerification].[OwnedSchema]
    (
      SchemaId INT IDENTITY(1,1),
      SchemaName VARCHAR(100) NOT NULL,
      CONSTRAINT [PK_OwnedSchema] PRIMARY KEY CLUSTERED ([SchemaId] ASC)
    );
END
GO
