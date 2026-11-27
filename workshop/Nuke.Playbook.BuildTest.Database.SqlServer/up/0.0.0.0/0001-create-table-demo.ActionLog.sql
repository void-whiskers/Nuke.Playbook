SET NOCOUNT ON;
GO;
SET ANSI_NULLS ON;
GO;
SET QUOTED_IDENTIFIER ON;
GO;
IF NOT EXISTS (SELECT * FROM sys.objects WHERE object_id = OBJECT_ID(N'[demo].[ActionLog]') AND type in (N'U'))
BEGIN
CREATE TABLE [demo].[ActionLog](
	[Id] [int] IDENTITY(1,1) NOT NULL,
	[Action] [varchar](255) NOT NULL,
	[Email] [nvarchar](255) NOT NULL,
	[Duration] [decimal](21, 7) NULL,
	[Records] [int] NULL,
	[CacheHit] [bit] NOT NULL,
	[CacheHits] [int] NULL,
	[Text] [varchar](max) NULL,
	[AddedBy] [int] NULL,
	[AddedDate] [datetime2](7) NOT NULL,
	[UpdatedBy] [int] NULL,
	[UpdatedDate] [datetime2](7) NOT NULL,
 CONSTRAINT [PK_ActionLog] PRIMARY KEY CLUSTERED 
(
	[Id] ASC
)WITH (STATISTICS_NORECOMPUTE = OFF, IGNORE_DUP_KEY = OFF, OPTIMIZE_FOR_SEQUENTIAL_KEY = OFF) ON [PRIMARY]
) ON [PRIMARY] TEXTIMAGE_ON [PRIMARY]
END
GO
IF NOT EXISTS (SELECT * FROM sys.objects WHERE object_id = OBJECT_ID(N'[demo].[DF_ActionLog_AddedDate]') AND type = 'D')
BEGIN
ALTER TABLE [demo].[ActionLog] ADD  CONSTRAINT [DF_ActionLog_AddedDate]  DEFAULT (getutcdate()) FOR [AddedDate]
END
GO
IF NOT EXISTS (SELECT * FROM sys.objects WHERE object_id = OBJECT_ID(N'[demo].[DF_ActionLog_UpdatedDate]') AND type = 'D')
BEGIN
ALTER TABLE [demo].[ActionLog] ADD  CONSTRAINT [DF_ActionLog_UpdatedDate]  DEFAULT (getutcdate()) FOR [UpdatedDate]
END
GO
