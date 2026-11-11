CREATE TABLE IF NOT EXISTS "DatabaseVerification"."IgnoreList"
(
    "IgnoreListId" SERIAL CONSTRAINT "PK_IgnoreList" PRIMARY KEY,
    "SchemaId" INT NOT NULL CONSTRAINT "FK_IgnoreList_OwnedSchema" REFERENCES "DatabaseVerification"."OwnedSchema" ("SchemaId"),
    "ObjectName" TEXT NOT NULL
);
