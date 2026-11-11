SET NOCOUNT ON;
GO;
SET ANSI_NULLS ON;
GO;
SET QUOTED_IDENTIFIER ON;
GO;
IF NOT EXISTS (SELECT * FROM sys.objects WHERE object_id = OBJECT_ID(N'[demo].[AccessPolicy]') AND type in (N'U'))
BEGIN
CREATE TABLE [demo].[AccessPolicy](
	[Id] [int] IDENTITY(1,1) NOT NULL,
	[Active] [bit] NOT NULL,
	[Manage] [bit] NOT NULL,
	[Listen] [bit] NOT NULL,
	[Send] [bit] NOT NULL,
	[Email] [varchar](255) NULL,
	[AddedBy] [int] NULL,
	[AddedDate] [datetime2](7) NOT NULL,
	[UpdatedBy] [int] NULL,
	[UpdatedDate] [datetime2](7) NOT NULL,
	[PrimaryKey] [varchar](50) NULL,
	[SecondaryKey] [varchar](50) NULL,
	[Name] [varchar](50) NULL,
	[Tag] [varchar](50) NULL,
	[ExpiryInMinutes] [bigint] NULL,
 CONSTRAINT [PK_AccessPolicy] PRIMARY KEY CLUSTERED 
(
	[Id] ASC
)WITH (STATISTICS_NORECOMPUTE = OFF, IGNORE_DUP_KEY = OFF, OPTIMIZE_FOR_SEQUENTIAL_KEY = OFF) ON [PRIMARY]
) ON [PRIMARY]
END
GO
IF NOT EXISTS (SELECT * FROM sys.objects WHERE object_id = OBJECT_ID(N'[demo].[DF_AccessPolicy_Active]') AND type = 'D')
BEGIN
ALTER TABLE [demo].[AccessPolicy] ADD  CONSTRAINT [DF_AccessPolicy_Active]  DEFAULT ((1)) FOR [Active]
END
GO
IF NOT EXISTS (SELECT * FROM sys.objects WHERE object_id = OBJECT_ID(N'[demo].[DF_AccessPolicy_AddedDate]') AND type = 'D')
BEGIN
ALTER TABLE [demo].[AccessPolicy] ADD  CONSTRAINT [DF_AccessPolicy_AddedDate]  DEFAULT (getutcdate()) FOR [AddedDate]
END
GO
IF NOT EXISTS (SELECT * FROM sys.objects WHERE object_id = OBJECT_ID(N'[demo].[DF_AccessPolicy_UpdatedDate]') AND type = 'D')
BEGIN
ALTER TABLE [demo].[AccessPolicy] ADD  CONSTRAINT [DF_AccessPolicy_UpdatedDate]  DEFAULT (getutcdate()) FOR [UpdatedDate]
END
GO
