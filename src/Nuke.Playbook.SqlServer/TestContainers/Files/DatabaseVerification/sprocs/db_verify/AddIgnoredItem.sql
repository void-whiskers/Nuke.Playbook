SET NOCOUNT ON;
GO;
SET ANSI_NULLS ON;
GO;
SET QUOTED_IDENTIFIER ON;
GO;

CREATE OR ALTER PROCEDURE [DatabaseVerification].[AddIgnoredItem]
(
  @schemaName VARCHAR(100),
  @objectName VARCHAR(MAX)
)
AS
  -- =============================================
-- Author:		Will Smith
-- Create date: 2020-05-09
-- Description:	adds an ignored item from a given schema to the ignore list.
--              these will be skipped from recompilation and added to the results as a skipped object.
-- =============================================
BEGIN
  DECLARE @schemaId INT
  SELECT @schemaId = s.[SchemaId] FROM [DatabaseVerification].[OwnedSchema] s WHERE s.[SchemaName] = @schemaName

  IF EXISTS (
    SELECT
      o.[name]
    FROM
      [sys].[objects] o
        INNER JOIN [sys].[schemas] s
          ON o.[schema_id] = s.[schema_id]
        INNER JOIN[DatabaseVerification].[OwnedSchema] os
          ON s.[name] = os.[SchemaName]
    WHERE
      o.[type] IN ('P', N'FN', N'IF', N'TF', N'FS', N'FT', 'V')
      AND
      os.[SchemaId] = @SchemaId
      AND
      o.[name] = @objectName)
    BEGIN
      INSERT INTO [DatabaseVerification].[IgnoreList]
      ([SchemaId], [ObjectName])
      VALUES
        (@schemaId, @objectName)
      -- insert a skip in the status for ignored items.
      INSERT INTO [DatabaseVerification].[ScannedObject]
      ([SchemaId], [ObjectName], [TestResult], [Message])
      VALUES
        (@schemaId, '[' + @schemaName + '].[' + @objectName + ']',-1,'Skipped due to package configuration')
    END
END

GO;
