/* =====================================================================================
   RAD_INT_006_inbound_report.sql
   -------------------------------------------------------------------------------------
   Radiology interoperability — received revisions of external results (Phase 4b).

   Why a new table instead of a column on RAD_PatientImagingReport:
     · that table's key is a foreign key to the requisition (ImagingRequisitionId), so it holds
       exactly one report per order — it cannot represent a sequence of revisions;
     · a corrected result must not overwrite a signed one;
     · altering a legacy table is outside this programme's additive-only scope.

   So revisions are stored here, and the legacy row remains the current view. Nothing in this
   table is projected into the legacy report screen yet: recording and displaying are separate
   changes, and the second one needs the status vocabulary the legacy screens actually use.

   Idempotency: SourceControlId is the ORU's MSH-10 and is uniquely indexed. A retried message
   therefore writes nothing, while a corrected result — which necessarily carries a new control
   id — becomes revision n+1.

   Safe to re-run. Apply after RAD_INT_001..005.
   ===================================================================================== */

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID(N'dbo.RAD_INT_InboundReport', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.RAD_INT_InboundReport
    (
        InboundReportId      BIGINT         IDENTITY(1,1) NOT NULL,
        ImagingRequisitionId INT            NOT NULL,
        AccessionNumber      NVARCHAR(64)   NOT NULL,
        StudyInstanceUID     NVARCHAR(64)   NULL,
        ReportStatus         CHAR(1)        NOT NULL,
        ReportText           NVARCHAR(MAX)  NULL,
        SignedOn             DATETIME2(3)   NULL,
        SourceControlId      NVARCHAR(200)  NOT NULL,
        SourceApplication    NVARCHAR(180)  NULL,
        SourceFacility       NVARCHAR(180)  NULL,
        RevisionNumber       INT            NOT NULL,
        ReceivedOn           DATETIME2(3)   NOT NULL
            CONSTRAINT DF_RAD_INT_InboundReport_ReceivedOn DEFAULT (SYSUTCDATETIME()),
        CreatedBy            INT            NULL,
        CONSTRAINT PK_RAD_INT_InboundReport PRIMARY KEY CLUSTERED (InboundReportId),
        CONSTRAINT CK_RAD_INT_InboundReport_Status CHECK (ReportStatus IN ('F', 'P', 'C')),
        CONSTRAINT CK_RAD_INT_InboundReport_Revision CHECK (RevisionNumber >= 1)
    );
END
GO

/* One row per source message: this is what makes a retry idempotent. */
IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = N'UX_RAD_INT_InboundReport_ControlId'
                 AND object_id = OBJECT_ID(N'dbo.RAD_INT_InboundReport'))
BEGIN
    CREATE UNIQUE INDEX UX_RAD_INT_InboundReport_ControlId
        ON dbo.RAD_INT_InboundReport (SourceControlId);
END
GO

/* The read an operator or a future projection performs: revisions of one order, in order. */
IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = N'IX_RAD_INT_InboundReport_Requisition'
                 AND object_id = OBJECT_ID(N'dbo.RAD_INT_InboundReport'))
BEGIN
    CREATE INDEX IX_RAD_INT_InboundReport_Requisition
        ON dbo.RAD_INT_InboundReport (ImagingRequisitionId, RevisionNumber);
END
GO
