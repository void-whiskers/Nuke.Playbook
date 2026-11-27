SET NOCOUNT ON;
GO;
SET ANSI_NULLS ON;
GO;
SET QUOTED_IDENTIFIER ON;
GO;

IF NOT EXISTS (SELECT 1 FROM [sys].[objects] WHERE [object_id] = OBJECT_ID(N'[DatabaseVerification].[IgnoreList]') AND [type] IN (N'U'))
  BEGIN
    CREATE TABLE [DatabaseVerification].[IgnoreList]
    (
      IgnoreListId INT IDENTITY(1,1),
      SchemaId INT NOT NULL,
      ObjectName VARCHAR(MAX) NOT NULL,
      CONSTRAINT [PK_IgnoreList] PRIMARY KEY CLUSTERED ([IgnoreListId] ASC),
      CONSTRAINT [FK_IgnoreList_OwnedSchema] FOREIGN KEY([SchemaId]) REFERENCES [DatabaseVerification].[OwnedSchema] ([SchemaId])
    );
  END
GO
