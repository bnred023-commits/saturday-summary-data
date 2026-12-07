-- SQL Server (MSSQL) schema for Saturday Summary Engine
-- Uses a composite unique index on (LogDate, LogTime, UnitID) to guarantee
-- idempotent daily imports with zero duplicate rows.

CREATE TABLE [dbo].[InspectionLogs] (
    [Id]         BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    [LogDate]    VARCHAR(16)          NOT NULL,
    [LogTime]    VARCHAR(16)          NOT NULL,
    [ModelCode]  VARCHAR(32)          NOT NULL,
    [Belt]       VARCHAR(16)          NOT NULL,
    [JigNo]      VARCHAR(16)          NOT NULL,
    [UnitID]     VARCHAR(64)          NOT NULL,
    [StationID]  VARCHAR(32)          NOT NULL,
    [TestStatus] VARCHAR(16)          NOT NULL,
    [MetricA]    VARCHAR(32)          NULL,
    [MetricB]    VARCHAR(32)          NULL,
    [Result]     VARCHAR(16)          NOT NULL,
    [ImportedAt] DATETIME2(0)         NOT NULL DEFAULT SYSUTCDATETIME()
);
GO

CREATE UNIQUE NONCLUSTERED INDEX [UX_InspectionLogs_Dedup]
    ON [dbo].[InspectionLogs] ([LogDate], [LogTime], [UnitID]);
GO
