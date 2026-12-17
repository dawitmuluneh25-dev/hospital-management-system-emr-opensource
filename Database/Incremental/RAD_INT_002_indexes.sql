/* =====================================================================================
   RAD_INT_002_indexes.sql
   -------------------------------------------------------------------------------------
   Radiology interoperability — indexes and uniqueness constraints for the `RAD_INT_*`
   tables (plan §7.1, §11). Run after RAD_INT_001_tables.sql.

   Target database : the EMR database.
   Contract        : additive; creates indexes only when absent. Re-runnable.
   Why these keys  : `StudyInstanceUID` uniqueness is the idempotency guarantee for study
                     registration; `IdempotencyKey` uniqueness is the at-least-once outbox
                     guarantee. Both are correctness constraints, not tuning.
   ===================================================================================== */

SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

IF DB_NAME() IN ('master', 'msdb', 'model', 'tempdb')
BEGIN
    THROW 51000, 'RAD_INT_002: run this script against the EMR database, not against a system database.', 1;
END;
GO

/* Unique: one index row per study, one outbox row per idempotency key, one row per viewer jti. */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'UX_RAD_INT_Study_StudyInstanceUID' AND object_id = OBJECT_ID('dbo.RAD_INT_Study'))
    CREATE UNIQUE INDEX UX_RAD_INT_Study_StudyInstanceUID ON dbo.RAD_INT_Study (StudyInstanceUID);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'UX_RAD_INT_Outbox_IdempotencyKey' AND object_id = OBJECT_ID('dbo.RAD_INT_Outbox'))
    CREATE UNIQUE INDEX UX_RAD_INT_Outbox_IdempotencyKey ON dbo.RAD_INT_Outbox (IdempotencyKey);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'UX_RAD_INT_ViewerToken_Jti' AND object_id = OBJECT_ID('dbo.RAD_INT_ViewerToken'))
    CREATE UNIQUE INDEX UX_RAD_INT_ViewerToken_Jti ON dbo.RAD_INT_ViewerToken (Jti);
GO

/* Study lookups: by patient (study list), by accession (correlation), by requisition (link). */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_RAD_INT_Study_PatientId' AND object_id = OBJECT_ID('dbo.RAD_INT_Study'))
    CREATE INDEX IX_RAD_INT_Study_PatientId ON dbo.RAD_INT_Study (PatientId) INCLUDE (StudyDate, Modality, StorageBackend, IsAvailable);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_RAD_INT_Study_AccessionNumber' AND object_id = OBJECT_ID('dbo.RAD_INT_Study'))
    CREATE INDEX IX_RAD_INT_Study_AccessionNumber ON dbo.RAD_INT_Study (AccessionNumber);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_RAD_INT_Study_Requisition' AND object_id = OBJECT_ID('dbo.RAD_INT_Study'))
    CREATE INDEX IX_RAD_INT_Study_Requisition ON dbo.RAD_INT_Study (ImagingRequisitionId);
GO

/* Unmatched worklist: open rows oldest first. */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_RAD_INT_UnmatchedStudy_Open' AND object_id = OBJECT_ID('dbo.RAD_INT_UnmatchedStudy'))
    CREATE INDEX IX_RAD_INT_UnmatchedStudy_Open ON dbo.RAD_INT_UnmatchedStudy (ResolvedStudyIndexId, ReceivedOn);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_RAD_INT_UnmatchedStudy_StudyInstanceUID' AND object_id = OBJECT_ID('dbo.RAD_INT_UnmatchedStudy'))
    CREATE INDEX IX_RAD_INT_UnmatchedStudy_StudyInstanceUID ON dbo.RAD_INT_UnmatchedStudy (StudyInstanceUID);
GO

/* Links: by study and by requisition (report/state views). */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_RAD_INT_StudyLink_Study' AND object_id = OBJECT_ID('dbo.RAD_INT_StudyLink'))
    CREATE INDEX IX_RAD_INT_StudyLink_Study ON dbo.RAD_INT_StudyLink (StudyIndexId);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_RAD_INT_StudyLink_Requisition' AND object_id = OBJECT_ID('dbo.RAD_INT_StudyLink'))
    CREATE INDEX IX_RAD_INT_StudyLink_Requisition ON dbo.RAD_INT_StudyLink (ImagingRequisitionId);
GO

/* Message log: dedupe by control id, corridor queries by time/status. */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_RAD_INT_MessageLog_ControlId' AND object_id = OBJECT_ID('dbo.RAD_INT_MessageLog'))
    CREATE INDEX IX_RAD_INT_MessageLog_ControlId ON dbo.RAD_INT_MessageLog (ControlId);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_RAD_INT_MessageLog_Status_Time' AND object_id = OBJECT_ID('dbo.RAD_INT_MessageLog'))
    CREATE INDEX IX_RAD_INT_MessageLog_Status_Time ON dbo.RAD_INT_MessageLog (Status, FirstSeenOn);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_RAD_INT_MessageLog_AccessionNumber' AND object_id = OBJECT_ID('dbo.RAD_INT_MessageLog'))
    CREATE INDEX IX_RAD_INT_MessageLog_AccessionNumber ON dbo.RAD_INT_MessageLog (AccessionNumber);
GO

/* Outbox worker: due rows in state PENDING, oldest attempt first. */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_RAD_INT_Outbox_Due' AND object_id = OBJECT_ID('dbo.RAD_INT_Outbox'))
    CREATE INDEX IX_RAD_INT_Outbox_Due ON dbo.RAD_INT_Outbox (State, NextAttemptOn);
GO

/* Workflow timeline per requisition. */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_RAD_INT_WorkflowEvent_Requisition' AND object_id = OBJECT_ID('dbo.RAD_INT_WorkflowEvent'))
    CREATE INDEX IX_RAD_INT_WorkflowEvent_Requisition ON dbo.RAD_INT_WorkflowEvent (ImagingRequisitionId, OccurredOn);
GO

/* Viewer-token housekeeping: expiry sweep, and per-study issue audit. */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_RAD_INT_ViewerToken_Expiry' AND object_id = OBJECT_ID('dbo.RAD_INT_ViewerToken'))
    CREATE INDEX IX_RAD_INT_ViewerToken_Expiry ON dbo.RAD_INT_ViewerToken (ExpiresOn) INCLUDE (ConsumedOn);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_RAD_INT_ViewerToken_Study' AND object_id = OBJECT_ID('dbo.RAD_INT_ViewerToken'))
    CREATE INDEX IX_RAD_INT_ViewerToken_Study ON dbo.RAD_INT_ViewerToken (StudyInstanceUID, UserId);
GO

/* Endpoint routing lookups. */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_RAD_INT_Endpoint_Kind_Active' AND object_id = OBJECT_ID('dbo.RAD_INT_Endpoint'))
    CREATE INDEX IX_RAD_INT_Endpoint_Kind_Active ON dbo.RAD_INT_Endpoint (Kind, IsActive);
GO

/* Dead-letter worklist. */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_RAD_INT_DeadLetter_Open' AND object_id = OBJECT_ID('dbo.RAD_INT_DeadLetter'))
    CREATE INDEX IX_RAD_INT_DeadLetter_Open ON dbo.RAD_INT_DeadLetter (FirstFailedOn) INCLUDE (ReplayedOn);
GO

IF NOT EXISTS (SELECT 1 FROM dbo.RAD_INT_SchemaVersion WHERE ScriptName = N'RAD_INT_002_indexes.sql')
BEGIN
    INSERT INTO dbo.RAD_INT_SchemaVersion (ScriptName, AppliedOn, AppliedBy)
    VALUES (N'RAD_INT_002_indexes.sql', SYSUTCDATETIME(), SUSER_SNAME());
END;
GO

PRINT 'RAD_INT_002_indexes.sql: applied (idempotent — safe to run again).';
GO
