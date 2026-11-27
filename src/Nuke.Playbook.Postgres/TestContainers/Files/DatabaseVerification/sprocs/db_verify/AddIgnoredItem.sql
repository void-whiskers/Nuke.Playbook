CREATE OR REPLACE FUNCTION "DatabaseVerification"."AddIgnoredItem"(schemaName TEXT, objectName TEXT)
RETURNS void
LANGUAGE plpgsql
AS $$
DECLARE
    ownedSchemaId INT;
    objectExists BOOLEAN;
BEGIN
    SELECT os."SchemaId" INTO ownedSchemaId
    FROM "DatabaseVerification"."OwnedSchema" os
    WHERE os."SchemaName" = schemaName;

    SELECT EXISTS (
        SELECT 1
        FROM pg_class c
        JOIN pg_namespace n ON n.oid = c.relnamespace
        WHERE n.nspname = schemaName AND c.relname = objectName AND c.relkind = 'v'

        UNION ALL

        SELECT 1
        FROM pg_proc p
        JOIN pg_namespace n ON n.oid = p.pronamespace
        WHERE n.nspname = schemaName AND p.proname = objectName AND p.prokind IN ('f', 'p')
    ) INTO objectExists;

    IF objectExists THEN
        INSERT INTO "DatabaseVerification"."IgnoreList" ("SchemaId", "ObjectName")
        VALUES (ownedSchemaId, objectName);

        -- insert a skip in the status for ignored items.
        INSERT INTO "DatabaseVerification"."ScannedObject" ("SchemaId", "ObjectName", "TestResult", "Message")
        VALUES (ownedSchemaId, format('%s.%s', schemaName, objectName), -1, 'Skipped due to package configuration');
    END IF;
END;
$$;
