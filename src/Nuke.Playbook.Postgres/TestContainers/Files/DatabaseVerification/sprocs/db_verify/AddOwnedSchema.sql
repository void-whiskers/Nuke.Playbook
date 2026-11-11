CREATE OR REPLACE FUNCTION "DatabaseVerification"."AddOwnedSchema"(schemaName TEXT)
RETURNS void
LANGUAGE plpgsql
AS $$
BEGIN
    INSERT INTO "DatabaseVerification"."OwnedSchema" ("SchemaName") VALUES (schemaName);
END;
$$;
