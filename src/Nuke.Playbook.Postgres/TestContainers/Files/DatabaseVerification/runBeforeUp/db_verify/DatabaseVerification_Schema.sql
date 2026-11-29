CREATE SCHEMA IF NOT EXISTS "DatabaseVerification";

-- static analysis of function/trigger bodies in VerifyOwnedSchema - installed into this schema
-- so it's always referenced fully-qualified rather than relying on search_path
CREATE EXTENSION IF NOT EXISTS plpgsql_check SCHEMA "DatabaseVerification";
