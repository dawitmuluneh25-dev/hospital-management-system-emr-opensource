/* =====================================================================================
   RAD_INT_007_seed_report_intake_flag.sql
   -------------------------------------------------------------------------------------
   Radiology interoperability — the inbound result flag (Phase 4b).

   `Radiology.Integration.ReportIntake` gates whether an external ORU^R01 may be recorded
   against a requisition. It is separate from `Radiology.Integration.ResultDelivery`, which
   governs the outbound direction: a site may legitimately want to send results long before it
   is willing to let a vendor system write into its own reports.

   Seeded as '0'. A flag that is absent reads as off, which is the safe default but an
   unhelpful one to debug — the whole point of seeding is that the row exists and an operator
   can see it and turn it on deliberately.

   Safe to re-run: the insert is guarded on ParameterName.

   Apply after RAD_INT_001_tables.sql.
   ===================================================================================== */

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID(N'dbo.CORE_CFG_Parameters', N'U') IS NULL
BEGIN
    THROW 51023, 'RAD_INT_007: CORE_CFG_Parameters is missing; apply the base schema first.', 1;
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.CORE_CFG_Parameters
               WHERE ParameterGroupName = N'Radiology'
                 AND ParameterName = N'Radiology.Integration.ReportIntake')
BEGIN
    INSERT INTO dbo.CORE_CFG_Parameters
        (ParameterGroupName, ParameterName, ParameterValue, ValueDataType, Description, ParameterType)
    VALUES
        (N'Radiology',
         N'Radiology.Integration.ReportIntake',
         N'0',
         N'bit',
         N'Record inbound ORU^R01 results against a requisition. 0 = refused with AE.',
         N'Integration');
END
GO
