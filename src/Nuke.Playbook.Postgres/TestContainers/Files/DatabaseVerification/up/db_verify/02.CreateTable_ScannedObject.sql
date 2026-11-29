CREATE TABLE IF NOT EXISTS "DatabaseVerification"."ScannedObject"
(
    "ScannedObjectId" SERIAL CONSTRAINT "PK_ScannedObject" PRIMARY KEY,
    "SchemaId" INT NOT NULL CONSTRAINT "FK_ScannedObject_OwnedSchema" REFERENCES "DatabaseVerification"."OwnedSchema" ("SchemaId"),
    "ObjectName" TEXT NOT NULL,
    "TestResult" INT NOT NULL CONSTRAINT "DF_ScannedObject_TestResult" DEFAULT 0,
    "Message" TEXT NULL
);
