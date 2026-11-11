SET NOCOUNT ON;
GO;
SET ANSI_NULLS ON;
GO;
SET QUOTED_IDENTIFIER ON;
GO;
IF NOT EXISTS (SELECT * FROM sys.objects WHERE object_id = OBJECT_ID(N'[demo].[QueryAccessPolicy]') AND type in (N'P', N'PC'))
BEGIN
EXEC dbo.sp_executesql @statement = N'CREATE PROCEDURE [demo].[QueryAccessPolicy] AS' 
END
GO


ALTER PROCEDURE [demo].[QueryAccessPolicy]
(
    @Email varchar(255),
    @Date datetime
)
AS
BEGIN
    SET NOCOUNT ON

    SELECT
        ap.[Id],
        ap.[Active],
        ap.[Manage],
        ap.[Listen],
        ap.[Send],
        ap.[Email],
        ap.[AddedBy], 
        ap.[AddedDate],
        ap.[UpdatedBy], 
        ap.[UpdatedDate],
        ap.[PrimaryKey],
        ap.[SecondaryKey],
        ap.[Name],
        ap.[Tag],
        ap.[ExpiryInMinutes]
    FROM
        [demo].[AccessPolicy] ap
    WHERE
        ap.Email = @Email
    AND
        ap.UpdatedDate >= @Date

END
GO
