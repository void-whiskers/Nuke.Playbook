-- verifies every view/function/procedure/trigger owned by a schema still holds up against the
-- current catalog. Views get re-run through CREATE OR REPLACE from their own stored definition
-- (pg_get_viewdef), which forces Postgres to re-resolve every reference - anything dangling raises
-- straight into the EXCEPTION block below. Functions/procedures (and the function a trigger fires)
-- get the same CREATE OR REPLACE re-run to catch outright syntax errors, then plpgsql_check_function_tb
-- on top of that to statically check the body itself - Postgres doesn't validate table/column
-- references inside a plpgsql body at CREATE time, and pg_depend doesn't track them either, so
-- re-creating the routine alone would never catch a dangling reference living inside the body.
CREATE OR REPLACE FUNCTION "DatabaseVerification"."VerifyOwnedSchema"(schemaId INT)
RETURNS void
LANGUAGE plpgsql
AS $$
DECLARE
    ownedSchemaName TEXT;
    obj RECORD;
    objDefinition TEXT;
    errMessage TEXT;
    checkResult RECORD;
    checkErrors TEXT;
BEGIN
    SELECT os."SchemaName" INTO ownedSchemaName
    FROM "DatabaseVerification"."OwnedSchema" os
    WHERE os."SchemaId" = schemaId;

    IF ownedSchemaName IS NULL THEN
        RAISE EXCEPTION 'Schema does not exist!';
    END IF;

    FOR obj IN
        SELECT c.relname AS object_name, c.oid AS object_oid, 'view'::text AS object_kind, NULL::oid AS check_oid
        FROM pg_class c
        JOIN pg_namespace n ON n.oid = c.relnamespace
        LEFT JOIN "DatabaseVerification"."IgnoreList" il
            ON il."SchemaId" = schemaId AND il."ObjectName" = c.relname
        WHERE n.nspname = ownedSchemaName
          AND c.relkind = 'v'
          AND il."IgnoreListId" IS NULL

        UNION ALL

        SELECT p.proname AS object_name, p.oid AS object_oid,
               CASE p.prokind WHEN 'p' THEN 'procedure' ELSE 'function' END AS object_kind,
               p.oid AS check_oid
        FROM pg_proc p
        JOIN pg_namespace n ON n.oid = p.pronamespace
        LEFT JOIN "DatabaseVerification"."IgnoreList" il
            ON il."SchemaId" = schemaId AND il."ObjectName" = p.proname
        WHERE n.nspname = ownedSchemaName
          AND p.prokind IN ('f', 'p')
          AND il."IgnoreListId" IS NULL

        UNION ALL

        -- triggers owned by tables in the schema, excluding internal/constraint triggers (foreign
        -- keys etc show up in pg_trigger too, but they're not user objects we want to scan)
        SELECT t.tgname AS object_name, t.oid AS object_oid, 'trigger'::text AS object_kind, t.tgfoid AS check_oid
        FROM pg_trigger t
        JOIN pg_class c ON c.oid = t.tgrelid
        JOIN pg_namespace n ON n.oid = c.relnamespace
        LEFT JOIN "DatabaseVerification"."IgnoreList" il
            ON il."SchemaId" = schemaId AND il."ObjectName" = t.tgname
        WHERE n.nspname = ownedSchemaName
          AND NOT t.tgisinternal
          AND il."IgnoreListId" IS NULL
    LOOP
        BEGIN
            IF obj.object_kind = 'view' THEN
                objDefinition := format('CREATE OR REPLACE VIEW %I.%I AS %s', ownedSchemaName, obj.object_name, pg_get_viewdef(obj.object_oid));
                EXECUTE objDefinition;
            ELSE
                -- a trigger's own "definition" is just the function it fires - nothing to recreate
                -- for the trigger itself, only its function is worth re-running/checking
                IF obj.object_kind != 'trigger' THEN
                    objDefinition := pg_get_functiondef(obj.check_oid);
                    EXECUTE objDefinition;
                END IF;

                checkErrors := NULL;
                FOR checkResult IN
                    SELECT * FROM "DatabaseVerification".plpgsql_check_function_tb(obj.check_oid::regprocedure)
                    WHERE level = 'error'
                LOOP
                    checkErrors := COALESCE(checkErrors || '; ', '') || format('line %s: %s', checkResult.lineno, checkResult.message);
                END LOOP;

                IF checkErrors IS NOT NULL THEN
                    RAISE EXCEPTION '%', checkErrors;
                END IF;
            END IF;

            INSERT INTO "DatabaseVerification"."ScannedObject" ("SchemaId", "ObjectName", "TestResult")
            VALUES (schemaId, format('%s.%s', ownedSchemaName, obj.object_name), 1);
        EXCEPTION WHEN OTHERS THEN
            GET STACKED DIAGNOSTICS errMessage = MESSAGE_TEXT;

            INSERT INTO "DatabaseVerification"."ScannedObject" ("SchemaId", "ObjectName", "TestResult", "Message")
            VALUES (schemaId, format('%s.%s', ownedSchemaName, obj.object_name), 0, errMessage);
        END;
    END LOOP;
END;
$$;
