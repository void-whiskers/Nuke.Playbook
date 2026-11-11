SET NOCOUNT ON;
GO;
SET ANSI_NULLS ON;
GO;
SET QUOTED_IDENTIFIER ON;
GO;

CREATE OR ALTER PROCEDURE [DatabaseVerification].[AddOwnedSchema]
(
  @schemaName VARCHAR(100)
)
AS
  -- =============================================
-- Author:		Will Smith
-- Create date: 2020-05-09
-- Description:	adds a schema into the test run.
--              all objects within the schema will be recompiled, unless explicitly ignored
-- =============================================
BEGIN
  INSERT INTO [DatabaseVerification].[OwnedSchema]([SchemaName])VALUES(@schemaName)
END

GO;
