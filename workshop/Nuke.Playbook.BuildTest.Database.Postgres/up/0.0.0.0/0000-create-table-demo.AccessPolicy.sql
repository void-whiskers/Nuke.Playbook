CREATE TABLE IF NOT EXISTS demo."AccessPolicy" (
    "Id" SERIAL PRIMARY KEY,
    "Active" BOOLEAN NOT NULL DEFAULT TRUE,
    "Manage" BOOLEAN NOT NULL,
    "Listen" BOOLEAN NOT NULL,
    "Send" BOOLEAN NOT NULL,
    "Email" VARCHAR(255),
    "AddedBy" INT,
    "AddedDate" TIMESTAMP NOT NULL DEFAULT (now() AT TIME ZONE 'utc'),
    "UpdatedBy" INT,
    "UpdatedDate" TIMESTAMP NOT NULL DEFAULT (now() AT TIME ZONE 'utc'),
    "PrimaryKey" VARCHAR(50),
    "SecondaryKey" VARCHAR(50),
    "Name" VARCHAR(50),
    "Tag" VARCHAR(50),
    "ExpiryInMinutes" BIGINT
);
