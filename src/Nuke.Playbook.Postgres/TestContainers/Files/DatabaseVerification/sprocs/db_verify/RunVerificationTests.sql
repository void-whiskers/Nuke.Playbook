-- add schemas to the test via SELECT "DatabaseVerification"."AddOwnedSchema"('schema')
-- ignore a specific object in a schema from the test run via SELECT "DatabaseVerification"."AddIgnoredItem"('schema', 'ignoredItemName')
CREATE OR REPLACE FUNCTION "DatabaseVerification"."RunVerificationTests"()
RETURNS TABLE("SchemaName" VARCHAR, "ObjectName" TEXT, "TestResult" INT, "Message" TEXT)
LANGUAGE plpgsql
AS $$
DECLARE
    ownedSchema RECORD;
BEGIN
    FOR ownedSchema IN SELECT os."SchemaId" FROM "DatabaseVerification"."OwnedSchema" os
    LOOP
        PERFORM "DatabaseVerification"."VerifyOwnedSchema"(ownedSchema."SchemaId");
    END LOOP;

    RETURN QUERY
    SELECT os."SchemaName", so."ObjectName", so."TestResult", so."Message"
    FROM "DatabaseVerification"."ScannedObject" so
    INNER JOIN "DatabaseVerification"."OwnedSchema" os ON so."SchemaId" = os."SchemaId"
    ORDER BY so."TestResult";
END;
$$;
