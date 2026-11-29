SET NOCOUNT ON;
GO;
SET ANSI_NULLS ON;
GO;
SET QUOTED_IDENTIFIER ON;
GO;
IF NOT EXISTS (SELECT * FROM sys.indexes WHERE object_id = OBJECT_ID(N'[demo].[AccessPolicy]') AND name = N'IX_AccessPolicy_Email_inc_AddedDate_UpdatedDate')
CREATE NONCLUSTERED INDEX [IX_AccessPolicy_Email_inc_AddedDate_UpdatedDate] ON [demo].[AccessPolicy]
(
	[Email] ASC	
)
INCLUDE([AddedDate], [UpdatedDate]) WITH (STATISTICS_NORECOMPUTE = OFF, DROP_EXISTING = OFF, ONLINE = OFF, OPTIMIZE_FOR_SEQUENTIAL_KEY = OFF) ON [PRIMARY]
GO