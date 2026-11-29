SET NOCOUNT ON;
GO;
SET ANSI_NULLS ON;
GO;
SET QUOTED_IDENTIFIER ON;
GO;

IF NOT EXISTS (SELECT 1 FROM [sys].[objects] WHERE [object_id] = OBJECT_ID(N'[DatabaseVerification].[ScannedObject]') AND [type] IN (N'U'))
  BEGIN
    CREATE TABLE [DatabaseVerification].[ScannedObject]
    (
      ScannedObjectId INT IDENTITY(1,1),
      SchemaId INT NOT NULL,
      ObjectName VARCHAR(MAX) NOT NULL,
      TestResult INT CONSTRAINT [DF_ScannedObject_TestResult] DEFAULT (0) NOT NULL,
      Message VARCHAR(MAX) NULL,
      CONSTRAINT [PK_ScannedObject] PRIMARY KEY CLUSTERED ([ScannedObjectId] ASC),
      CONSTRAINT [FK_ScannedObject_OwnedSchema] FOREIGN KEY([SchemaId]) REFERENCES [DatabaseVerification].[OwnedSchema] ([SchemaId]),

    );
  END
GO
