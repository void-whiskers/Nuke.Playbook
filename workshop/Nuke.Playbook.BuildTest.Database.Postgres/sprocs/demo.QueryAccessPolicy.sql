CREATE OR REPLACE FUNCTION demo."QueryAccessPolicy"(email VARCHAR(255), asOfDate TIMESTAMP)
RETURNS TABLE
(
    "Id" INT,
    "Active" BOOLEAN,
    "Manage" BOOLEAN,
    "Listen" BOOLEAN,
    "Send" BOOLEAN,
    "Email" VARCHAR(255),
    "AddedBy" INT,
    "AddedDate" TIMESTAMP,
    "UpdatedBy" INT,
    "UpdatedDate" TIMESTAMP,
    "PrimaryKey" VARCHAR(50),
    "SecondaryKey" VARCHAR(50),
    "Name" VARCHAR(50),
    "Tag" VARCHAR(50),
    "ExpiryInMinutes" BIGINT
)
LANGUAGE plpgsql
AS $$
BEGIN
    RETURN QUERY
    SELECT
        ap."Id",
        ap."Active",
        ap."Manage",
        ap."Listen",
        ap."Send",
        ap."Email",
        ap."AddedBy",
        ap."AddedDate",
        ap."UpdatedBy",
        ap."UpdatedDate",
        ap."PrimaryKey",
        ap."SecondaryKey",
        ap."Name",
        ap."Tag",
        ap."ExpiryInMinutes"
    FROM demo."AccessPolicy" ap
    WHERE ap."Email" = email
      AND ap."UpdatedDate" >= asOfDate;
END;
$$;
