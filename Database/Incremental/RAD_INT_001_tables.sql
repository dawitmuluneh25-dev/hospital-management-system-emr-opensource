/* =====================================================================================
   RAD_INT_001_tables.sql
   -------------------------------------------------------------------------------------
   Radiology interoperability — additive index/messaging tables (plan §7.1, §11).

   Target database : the EMR database (the one behind the `Connectionstring` setting).
   Contract        : ADDITIVE ONLY. Creates the ten `RAD_INT_*` tables. Never alters,
                     renames or drops an existing object, and never touches `RAD_*`/`DCM_*`.
   Idempotency     : every object is created only when absent, so the script can be run
                     repeatedly. Verify by running it twice — the second run must produce no
                     error and no duplicate rows.
   Versioning      : the script records itself in `RAD_INT_SchemaVersion` (decision DT-4:
                     no EF migrations in this repository).

   How to run
     * Local/dev instance only. Never against a hospital database.
     * SSMS / Azure Data Studio, or
       sqlcmd -S .\SQLEXPRESS -d <EmrDb> -E -b -i Database\Incremental\RAD_INT_001_tables.sql
     * Run in order: 001 (tables) → 002 (indexes) → 003 (feature flags).

   Storage rule (plan §7.3): these tables hold metadata only. No pixel data, ever.
   ===================================================================================== */

SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

IF DB_NAME() IN ('master', 'msdb', 'model', 'tempdb')
BEGIN
    THROW 51000, 'RAD_INT_001: run this script against the EMR database, not against a system database.', 1;
END;
GO

/* -------------------------------------------------------------------------------------
   1. Script registry
   ------------------------------------------------------------------------------------- */
IF OBJECT_ID('dbo.RAD_INT_SchemaVersion', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.RAD_INT_SchemaVersion
    (
        ScriptName  NVARCHAR(200) NOT NULL CONSTRAINT PK_RAD_INT_SchemaVersion PRIMARY KEY,
        AppliedOn   DATETIME2     NOT NULL CONSTRAINT DF_RAD_INT_SchemaVersion_AppliedOn DEFAULT (SYSUTCDATETIME()),
        AppliedBy   NVARCHAR(128) NULL,
        Checksum    VARCHAR(64)   NULL
    );
END;
GO

/* -------------------------------------------------------------------------------------
   2. Study index
   ------------------------------------------------------------------------------------- */
IF OBJECT_ID('dbo.RAD_INT_Study', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.RAD_INT_Study
    (
        StudyIndexId        INT            IDENTITY(1,1) NOT NULL CONSTRAINT PK_RAD_INT_Study PRIMARY KEY,
        StudyInstanceUID    NVARCHAR(64)   NOT NULL,
        AccessionNumber     NVARCHAR(32)   NULL,
        PatientId           NVARCHAR(32)   NULL,   -- null only while the study is unmatched
        PatientIdIssuer     NVARCHAR(64)   NULL,
        PatientVisitId      INT            NULL,
        ImagingRequisitionId INT           NULL,
        StudyDate           DATETIME2      NULL,   -- as sent by the modality (local convention)
        StudyDateUtc        DATETIME2      NULL,   -- same instant, normalised
        Modality            NVARCHAR(16)   NULL,
        StudyDescription    NVARCHAR(256)  NULL,
        SeriesCount         INT            NULL,
        InstanceCount       INT            NULL,
        StorageBackend      NVARCHAR(16)   NOT NULL CONSTRAINT DF_RAD_INT_Study_StorageBackend DEFAULT ('PACS'),
        PacsAeTitle         NVARCHAR(16)   NULL,
        IsAvailable         BIT            NOT NULL CONSTRAINT DF_RAD_INT_Study_IsAvailable DEFAULT (0),
        LastSyncedOn        DATETIME2      NULL,
        CreatedBy           INT            NULL,
        CreatedOn           DATETIME2      NULL,
        ModifiedBy          INT            NULL,
        ModifiedOn          DATETIME2      NULL
    );
END;
GO

/* -------------------------------------------------------------------------------------
   3. Study links (provenance of every study ↔ requisition/report association)
   ------------------------------------------------------------------------------------- */
IF OBJECT_ID('dbo.RAD_INT_StudyLink', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.RAD_INT_StudyLink
    (
        StudyLinkId          INT          IDENTITY(1,1) NOT NULL CONSTRAINT PK_RAD_INT_StudyLink PRIMARY KEY,
        StudyIndexId         INT          NOT NULL,
        ImagingRequisitionId INT          NULL,
        ImagingReportId      INT          NULL,
        LinkSource           NVARCHAR(16) NOT NULL,   -- MWL | ACCESSION | MANUAL
        CreatedBy            INT          NULL,
        CreatedOn            DATETIME2    NULL,
        ModifiedBy           INT          NULL,
        ModifiedOn           DATETIME2    NULL
    );
END;
GO

/* -------------------------------------------------------------------------------------
   4. Unmatched queue (studies with no resolvable patient/order)
   ------------------------------------------------------------------------------------- */
IF OBJECT_ID('dbo.RAD_INT_UnmatchedStudy', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.RAD_INT_UnmatchedStudy
    (
        UnmatchedId         INT           IDENTITY(1,1) NOT NULL CONSTRAINT PK_RAD_INT_UnmatchedStudy PRIMARY KEY,
        StudyInstanceUID    NVARCHAR(64)  NOT NULL,
        PatientIdRaw        NVARCHAR(64)  NULL,   -- PHI: never logged
        PatientNameRaw      NVARCHAR(256) NULL,   -- PHI: never logged
        AccessionRaw        NVARCHAR(64)  NULL,
        Reason              NVARCHAR(64)  NULL,   -- NO_PATIENT_ID | NO_ORDER | ...
        ReceivedOn          DATETIME2     NOT NULL CONSTRAINT DF_RAD_INT_UnmatchedStudy_ReceivedOn DEFAULT (SYSUTCDATETIME()),
        ResolvedStudyIndexId INT          NULL,
        CreatedBy           INT           NULL,
        CreatedOn           DATETIME2     NULL,
        ModifiedBy          INT           NULL,
        ModifiedOn          DATETIME2     NULL
    );
END;
GO

/* -------------------------------------------------------------------------------------
   5. Interface message log (the inbox)
   ------------------------------------------------------------------------------------- */
IF OBJECT_ID('dbo.RAD_INT_MessageLog', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.RAD_INT_MessageLog
    (
        MessageLogId    BIGINT        IDENTITY(1,1) NOT NULL CONSTRAINT PK_RAD_INT_MessageLog PRIMARY KEY,
        Direction       NVARCHAR(8)   NOT NULL,   -- IN | OUT
        Protocol        NVARCHAR(16)  NOT NULL,   -- DIMSE | DICOMWEB | HL7v2
        MessageType     NVARCHAR(32)  NULL,       -- C-STORE | ORU^R01 | ADT^A08 | ...
        ControlId       NVARCHAR(128) NULL,       -- MSH-10 / SOP Instance UID
        AccessionNumber NVARCHAR(32)  NULL,
        PayloadRef      NVARCHAR(512) NULL,       -- pointer only; the body lives in the payload store
        Status          NVARCHAR(16)  NOT NULL,   -- RECEIVED | PROCESSED | FAILED | DEAD_LETTER
        AttemptCount    INT           NOT NULL CONSTRAINT DF_RAD_INT_MessageLog_AttemptCount DEFAULT (0),
        FirstSeenOn     DATETIME2     NOT NULL CONSTRAINT DF_RAD_INT_MessageLog_FirstSeenOn DEFAULT (SYSUTCDATETIME()),
        LastAttemptOn   DATETIME2     NULL,
        ErrorText       NVARCHAR(1024) NULL,      -- error codes and field names only, no PHI
        CreatedBy       INT           NULL,
        CreatedOn       DATETIME2     NULL,
        ModifiedBy      INT           NULL,
        ModifiedOn      DATETIME2     NULL
    );
END;
GO

/* -------------------------------------------------------------------------------------
   6. Durable outbound queue
   ------------------------------------------------------------------------------------- */
IF OBJECT_ID('dbo.RAD_INT_Outbox', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.RAD_INT_Outbox
    (
        OutboxId        BIGINT         IDENTITY(1,1) NOT NULL CONSTRAINT PK_RAD_INT_Outbox PRIMARY KEY,
        Destination     NVARCHAR(128)  NOT NULL,
        PayloadType     NVARCHAR(32)   NOT NULL,
        PayloadJson     NVARCHAR(MAX)  NULL,
        IdempotencyKey  NVARCHAR(200)  NOT NULL,
        NextAttemptOn   DATETIME2      NOT NULL CONSTRAINT DF_RAD_INT_Outbox_NextAttemptOn DEFAULT (SYSUTCDATETIME()),
        AttemptCount    INT            NOT NULL CONSTRAINT DF_RAD_INT_Outbox_AttemptCount DEFAULT (0),
        State           NVARCHAR(16)   NOT NULL CONSTRAINT DF_RAD_INT_Outbox_State DEFAULT ('PENDING'),
        LastError       NVARCHAR(1024) NULL,
        CreatedBy       INT            NULL,
        CreatedOn       DATETIME2      NULL,
        ModifiedBy      INT            NULL,
        ModifiedOn      DATETIME2      NULL
    );
END;
GO

/* -------------------------------------------------------------------------------------
   7. Workflow / ATNA events
   ------------------------------------------------------------------------------------- */
IF OBJECT_ID('dbo.RAD_INT_WorkflowEvent', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.RAD_INT_WorkflowEvent
    (
        EventId              BIGINT        IDENTITY(1,1) NOT NULL CONSTRAINT PK_RAD_INT_WorkflowEvent PRIMARY KEY,
        ImagingRequisitionId INT           NOT NULL,
        FromState            NVARCHAR(32)  NULL,
        ToState              NVARCHAR(32)  NOT NULL,
        Actor                NVARCHAR(128) NULL,
        ActorType            NVARCHAR(16)  NOT NULL,   -- USER | SYSTEM | INTERFACE
        OccurredOn           DATETIME2     NOT NULL CONSTRAINT DF_RAD_INT_WorkflowEvent_OccurredOn DEFAULT (SYSUTCDATETIME()),
        Detail               NVARCHAR(1024) NULL          -- operational detail, never demographics
    );
END;
GO

/* -------------------------------------------------------------------------------------
   8. Study-scoped viewer tokens
   ------------------------------------------------------------------------------------- */
IF OBJECT_ID('dbo.RAD_INT_ViewerToken', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.RAD_INT_ViewerToken
    (
        TokenId          BIGINT       IDENTITY(1,1) NOT NULL CONSTRAINT PK_RAD_INT_ViewerToken PRIMARY KEY,
        Jti              UNIQUEIDENTIFIER NOT NULL,
        UserId           INT          NOT NULL,
        StudyInstanceUID NVARCHAR(64) NOT NULL,
        IssuedOn         DATETIME2    NOT NULL CONSTRAINT DF_RAD_INT_ViewerToken_IssuedOn DEFAULT (SYSUTCDATETIME()),
        ExpiresOn        DATETIME2    NOT NULL,
        -- Reserved, always NULL. Left from an abandoned single-use design: a viewer token must serve
        -- several reads to fill one viewer page, so nothing consumes it. See the entity remarks in
        -- InterfaceEntities.cs and 00-handoff.md section 8.19. Dropping the column is optional and
        -- needs no application change if it is done.
        ConsumedOn       DATETIME2    NULL,
        IssuerIp         NVARCHAR(64) NULL,
        CreatedBy        INT          NULL,
        CreatedOn        DATETIME2    NULL,
        ModifiedBy       INT          NULL,
        ModifiedOn       DATETIME2    NULL
    );
END;
GO

/* -------------------------------------------------------------------------------------
   9. Endpoint registry (PACS / RIS / modality)
   ------------------------------------------------------------------------------------- */
IF OBJECT_ID('dbo.RAD_INT_Endpoint', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.RAD_INT_Endpoint
    (
        EndpointId  INT           IDENTITY(1,1) NOT NULL CONSTRAINT PK_RAD_INT_Endpoint PRIMARY KEY,
        Name        NVARCHAR(128) NOT NULL,
        Kind        NVARCHAR(16)  NOT NULL,   -- PACS | RIS | MODALITY
        AeTitle     NVARCHAR(16)  NULL,
        Host        NVARCHAR(128) NULL,
        Port        INT           NULL,
        UseTls      BIT           NOT NULL CONSTRAINT DF_RAD_INT_Endpoint_UseTls DEFAULT (1),
        IsActive    BIT           NOT NULL CONSTRAINT DF_RAD_INT_Endpoint_IsActive DEFAULT (1),
        RoutingRule NVARCHAR(512) NULL,
        CreatedBy   INT           NULL,
        CreatedOn   DATETIME2     NULL,
        ModifiedBy  INT           NULL,
        ModifiedOn  DATETIME2     NULL
    );
END;
GO

/* -------------------------------------------------------------------------------------
   10. Dead letters
   ------------------------------------------------------------------------------------- */
IF OBJECT_ID('dbo.RAD_INT_DeadLetter', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.RAD_INT_DeadLetter
    (
        DeadLetterId  BIGINT        IDENTITY(1,1) NOT NULL CONSTRAINT PK_RAD_INT_DeadLetter PRIMARY KEY,
        Source        NVARCHAR(64)  NOT NULL,
        PayloadRef    NVARCHAR(512) NULL,
        Reason        NVARCHAR(1024) NULL,
        FirstFailedOn DATETIME2     NOT NULL CONSTRAINT DF_RAD_INT_DeadLetter_FirstFailedOn DEFAULT (SYSUTCDATETIME()),
        ReplayedOn    DATETIME2     NULL,
        ReplayedBy    NVARCHAR(128) NULL,
        CreatedBy     INT           NULL,
        CreatedOn     DATETIME2     NULL,
        ModifiedBy    INT           NULL,
        ModifiedOn    DATETIME2     NULL
    );
END;
GO

/* -------------------------------------------------------------------------------------
   11. Foreign keys into the clinical schema — NO ACTION, and only when the target exists.

   The plan requires referential integrity without cascades into clinical data. The guards let
   the same script run on a database that does not (yet) carry the EMR schema, which is what
   makes the idempotency test possible on a scratch database.
   ------------------------------------------------------------------------------------- */
IF OBJECT_ID('dbo.RAD_PatientImagingRequisition', 'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_RAD_INT_Study_Requisition')
BEGIN
    ALTER TABLE dbo.RAD_INT_Study WITH CHECK
        ADD CONSTRAINT FK_RAD_INT_Study_Requisition
        FOREIGN KEY (ImagingRequisitionId) REFERENCES dbo.RAD_PatientImagingRequisition (ImagingRequisitionId);
END;
GO

IF OBJECT_ID('dbo.RAD_PatientImagingRequisition', 'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_RAD_INT_StudyLink_Requisition')
BEGIN
    ALTER TABLE dbo.RAD_INT_StudyLink WITH CHECK
        ADD CONSTRAINT FK_RAD_INT_StudyLink_Requisition
        FOREIGN KEY (ImagingRequisitionId) REFERENCES dbo.RAD_PatientImagingRequisition (ImagingRequisitionId);
END;
GO

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_RAD_INT_StudyLink_Study')
BEGIN
    ALTER TABLE dbo.RAD_INT_StudyLink WITH CHECK
        ADD CONSTRAINT FK_RAD_INT_StudyLink_Study
        FOREIGN KEY (StudyIndexId) REFERENCES dbo.RAD_INT_Study (StudyIndexId);
END;
GO

/* -------------------------------------------------------------------------------------
   12. Record this script
   ------------------------------------------------------------------------------------- */
IF NOT EXISTS (SELECT 1 FROM dbo.RAD_INT_SchemaVersion WHERE ScriptName = N'RAD_INT_001_tables.sql')
BEGIN
    INSERT INTO dbo.RAD_INT_SchemaVersion (ScriptName, AppliedOn, AppliedBy)
    VALUES (N'RAD_INT_001_tables.sql', SYSUTCDATETIME(), SUSER_SNAME());
END;
GO

PRINT 'RAD_INT_001_tables.sql: applied (idempotent — safe to run again).';
GO
