/* =====================================================================================
   RAD_INT_009_seed_worklist_flag.sql
   -------------------------------------------------------------------------------------
   Radiology interoperability — the modality worklist flag (Phase 5).

   `Radiology.Integration.Worklist` gates `GET api/Integration/Radiology/worklist`, the read
   the gateway turns into a DICOM C-FIND response.

   Kept separate from `StudyRegistration` on purpose: a worklist response names patients who
   have not been imaged yet, and it exposes the schedule of a whole room. A site may want
   studies recorded before it is willing to publish a list of who is coming in.

   Seeded as '0'. A flag that is absent reads as off — safe, but unhelpful to debug, which is
   why the row is seeded rather than left to a missing-config guess.

   Safe to re-run: the insert is guarded on ParameterName.

   Apply after RAD_INT_001_tables.sql.
   ===================================================================================== */

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID(N'dbo.CORE_CFG_Parameters', N'U') IS NULL
BEGIN
    THROW 51025, 'RAD_INT_009: CORE_CFG_Parameters is missing; apply the base schema first.', 1;
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.CORE_CFG_Parameters
               WHERE ParameterGroupName = N'Radiology'
                 AND ParameterName = N'Radiology.Integration.Worklist')
BEGIN
    INSERT INTO dbo.CORE_CFG_Parameters
        (ParameterGroupName, ParameterName, ParameterValue, ValueDataType, Description, ParameterType)
    VALUES
        (N'Radiology',
         N'Radiology.Integration.Worklist',
         N'0',
         N'bit',
         N'Expose the modality worklist (scheduled imaging orders) to the gateway. 0 = a C-FIND is answered with no items.',
         N'Integration');
END
GO
