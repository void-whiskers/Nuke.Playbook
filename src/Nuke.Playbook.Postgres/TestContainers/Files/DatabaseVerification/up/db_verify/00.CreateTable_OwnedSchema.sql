CREATE TABLE IF NOT EXISTS "DatabaseVerification"."OwnedSchema"
(
    "SchemaId" SERIAL CONSTRAINT "PK_OwnedSchema" PRIMARY KEY,
    "SchemaName" VARCHAR(100) NOT NULL
);
