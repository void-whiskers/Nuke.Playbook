/* tom-lintbetter-disable disallow-cursors,delete-where */
SET NOCOUNT ON;
GO;
SET ANSI_NULLS ON;
GO;
SET QUOTED_IDENTIFIER ON;
GO;

CREATE OR ALTER PROCEDURE [DatabaseVerification].[VerifyOwnedSchema]
(
  @schemaId INT
)
AS
  -- =============================================
-- Author:		Will Smith
-- Create date: 2020-05-09
-- Description:	Executes a test run against a specified schema.
--              the schema MUST exist in [DatabaseVerification].[OwnedSchema]
-- =============================================
BEGIN

  IF NOT EXISTS (
    SELECT
      s.[name]
    FROM
      [sys].[schemas] s
        INNER JOIN
      [DatabaseVerification].[OwnedSchema] os
      ON os.[SchemaName] = s.[name]
    WHERE
      os.[SchemaId]=@schemaId)
    BEGIN
      THROW 50001, 'Schema does not exist!', 1;
    END

  DECLARE schemaObject CURSOR FOR
    (
      SELECT
        '[' + s.[name] + '].[' + o.[name] + ']' AS objectName
      FROM
        [sys].[objects] o
          INNER JOIN
        [sys].[schemas] s
        ON o.[schema_id] = s.[schema_id]
          INNER JOIN
        [DatabaseVerification].[OwnedSchema] os
        ON s.[name] = os.[SchemaName]
          LEFT JOIN
        [DatabaseVerification].[IgnoreList] il
        ON os.[SchemaId] = il.[SchemaId]
          AND o.[name] = il.[ObjectName]
      WHERE
        o.[type] IN ('P', N'FN', N'IF', N'TF', N'FS', N'FT', 'V', N'TR')
        AND
        os.[SchemaId] = @SchemaId
        AND
        il.[IgnoreListId] IS NULL

    );

  DECLARE @objectName SYSNAME;

  OPEN schemaObject;
  FETCH NEXT FROM schemaObject INTO @objectName;
  WHILE @@fetch_status=0
    BEGIN
      BEGIN TRY
        DECLARE @IsSchemaBound BIT = objectproperty(object_id(@objectName), 'IsSchemaBound');

        IF @IsSchemaBound = 0
          BEGIN
            EXEC [sys].[sp_refreshsqlmodule] @objectName;
          END

        DECLARE @MissingReferences TABLE
        (
          SchemaName NVARCHAR(MAX) NOT NULL,
          EntityName NVARCHAR(MAX) NOT NULL
        );
                
        DECLARE @ModuleSchema sysname = OBJECT_SCHEMA_NAME(OBJECT_ID(@objectName));

        INSERT INTO @MissingReferences
        SELECT
          COALESCE(d.[referenced_schema_name],IIF(@ModuleSchema <> N'dbo',@ModuleSchema + N'|dbo',@ModuleSchema)) AS SchemaName,
          d.[referenced_entity_name] AS EntityName
        FROM
          [sys].[sql_expression_dependencies] d
        INNER JOIN sys.objects AS o ON d.referencing_id = o.object_id
        WHERE d.[referenced_id] IS NULL
          -- if referenced database name is not null then we are looking in a different database... we cannot guarantee the schema of other databases.
          AND d.[referenced_database_name] IS NULL
          AND d.[referencing_id] = OBJECT_ID(@objectName)          
          AND (
            -- qualified: definitely missing, and not am xml alias
            (
                d.[referenced_schema_name] IS NOT NULL 
                AND NOT (
                    -- some schemas used for alias as update table from table T join other o  on t.id = o.id ...etc
                    d.[referenced_schema_name] IN (N'N', N'T')
                    -- ignore implicit entities
                    AND d.[referenced_entity_name] IN (N'value')
                    
                )
            )  -- common XML alias names
            -- unqualified: include only if name not present in @ModuleSchema nor dbo
           OR NOT EXISTS (
            SELECT 1
            FROM [sys].[objects] o
            WHERE o.[name] = d.[referenced_entity_name]
          AND SCHEMA_NAME(o.[schema_id]) IN (@ModuleSchema, N'dbo')
            )
            
          AND NOT
            (
            -- implicit tables in triggers            
            o.[type] IN (N'TR') AND d.[referenced_entity_name] IN (N'inserted', N'deleted', N'updated')
            -- temp table or variable
            OR d.referenced_entity_name LIKE '#%'
            OR d.referenced_entity_name LIKE '@%'
            )
            )

        IF EXISTS(SELECT 1 FROM @MissingReferences)
          BEGIN
            DECLARE @missingReferencesErrorMessage NVARCHAR(MAX);

            SELECT @missingReferencesErrorMessage = 'Missing references: ' + STRING_AGG('[' + [SchemaName] + '].[' +  [EntityName] + ']', ',')
            FROM @MissingReferences;

            THROW
              123456,
              @missingReferencesErrorMessage,
              0;
          END

        INSERT INTO [DatabaseVerification].[ScannedObject]
        ([SchemaId], [ObjectName],[TestResult])
        VALUES
          (@schemaId, @objectName, 1)

        -- noinspection SqlWithoutWhere
        DELETE FROM @MissingReferences
      END TRY
      BEGIN CATCH
        DECLARE @ErrorMessage NVARCHAR(4000);
        SELECT
          @ErrorMessage = ERROR_MESSAGE()

        INSERT INTO [DatabaseVerification].[ScannedObject]
        ([SchemaId], [ObjectName],[TestResult], [Message])
        VALUES
          (@schemaId, @objectName, 0, @ErrorMessage)

        -- noinspection SqlWithoutWhere
        DELETE FROM @MissingReferences
      END CATCH
      FETCH NEXT FROM schemaObject INTO @objectName;
    END;
  CLOSE schemaObject;
  DEALLOCATE schemaObject;
END;

GO;
