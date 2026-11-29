/* tom-lintbetter-disable disallow-cursors */
SET QUOTED_IDENTIFIER ON
GO
SET NOCOUNT ON
GO
SET ANSI_NULLS ON
GO
CREATE OR ALTER PROCEDURE [DatabaseVerification].[RunVerificationTests]
AS
  -- =============================================
-- Author:		Will Smith
-- Create date: 2020-05-09
-- Description:	Runs verification tests for the configured schemas
--              add schemas to the test via EXEC [DeploymnetVerification].[AddOwnedSchema] 'schema'
--              ignore a specific object in as schema from the test run via EXEC [DeploymnetVerification].[AddIgnoredItem] 'schema' 'ignoredItemName'
-- =============================================
BEGIN
  DECLARE Tests CURSOR FOR
    (
      SELECT
        os.[SchemaId]
      FROM
        [DatabaseVerification].[OwnedSchema] os
    );

  DECLARE @schemaId INT;

  OPEN Tests;
  FETCH NEXT FROM Tests INTO @schemaId;
  WHILE @@fetch_status=0
    BEGIN
      EXEC [DatabaseVerification].[VerifyOwnedSchema] @schemaId;
      FETCH NEXT FROM Tests INTO @schemaId;
    END;
  CLOSE Tests;
  DEALLOCATE Tests;

  SELECT
    os.[SchemaName],
    so.[ObjectName],
    so.[TestResult],
    so.[Message]
  FROM
    [DatabaseVerification].[ScannedObject] so
      INNER JOIN
    [DatabaseVerification].[OwnedSchema] os
    ON
      so.[SchemaId] = os.[SchemaId]
  ORDER BY
    so.[TestResult];

END;

GO;
