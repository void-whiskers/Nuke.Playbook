CREATE TABLE IF NOT EXISTS demo."ActionLog" (
    "Id" SERIAL PRIMARY KEY,
    "Action" VARCHAR(255) NOT NULL,
    "Email" VARCHAR(255) NOT NULL,
    "Duration" NUMERIC(21, 7),
    "Records" INT,
    "CacheHit" BOOLEAN NOT NULL,
    "CacheHits" INT,
    "Text" TEXT,
    "AddedBy" INT,
    "AddedDate" TIMESTAMP NOT NULL DEFAULT (now() AT TIME ZONE 'utc'),
    "UpdatedBy" INT,
    "UpdatedDate" TIMESTAMP NOT NULL DEFAULT (now() AT TIME ZONE 'utc')
);
