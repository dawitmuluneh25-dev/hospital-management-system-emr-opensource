/* =====================================================================================
   RAD_INT_004_seed_integration_flags.sql
   -------------------------------------------------------------------------------------
   Radiology interoperability — two flags that were missing from the seeded set.

   1. `Radiology.Integration.AdtUpdates` — gates inbound ADT recording (Phase 4).
   2. `Radiology.Integration.ViewerToken` — **defect fix.** The service calls
      EnsureEnabled(RadiologyFlagKeys.ViewerToken) before minting and before redeeming a token
      (RadiologyIntegrationService.cs, IssueViewerToken/RedeemViewerToken), but RAD_INT_003 never
      inserted a row for it. A missing row is read as "off", so viewer tokens were permanently
      disabled and could not be switched on through configuration at all. Found by the net461 smoke
      harness, which checks every key in RadiologyFlagKeys.All.

   Why a new script rather than editing RAD_INT_003: 003 has already been applied in environments, so
   editing it would leave two different files claiming the same version. Incremental scripts are the
   convention this repository adopted (DT-4).

   Contract        : additive rows only, both `0` (off). Existing values are never overwritten.

   Target database : the EMR database (the `CORE_CFG_Parameters` table lives there).
   ===================================================================================== */

SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

IF DB_NAME() IN ('master', 'msdb', 'model', 'tempdb')
BEGIN
    THROW 51010, 'RAD_INT_004: run this script against the EMR database, not against a system database.', 1;
END;
GO

IF OBJECT_ID('dbo.CORE_CFG_Parameters', 'U') IS NULL
BEGIN
    THROW 51011, 'RAD_INT_004: CORE_CFG_Parameters is missing — this is not the EMR database.', 1;
END;
GO

IF OBJECT_ID('dbo.RAD_INT_SchemaVersion', 'U') IS NULL
BEGIN
    THROW 51012, 'RAD_INT_004: run RAD_INT_001_tables.sql first.', 1;
END;
GO

/* Phase 4: inbound ADT recording. */
IF NOT EXISTS (SELECT 1 FROM dbo.CORE_CFG_Parameters
               WHERE ParameterGroupName = 'Radiology'
                 AND ParameterName = 'Radiology.Integration.AdtUpdates')
    INSERT INTO dbo.CORE_CFG_Parameters (ParameterGroupName, ParameterName, ParameterValue, ValueDataType, Description, ParameterType)
    VALUES ('Radiology', 'Radiology.Integration.AdtUpdates', '0', 'bit',
            'Allows POST /api/Integration/Radiology/adt: records inbound ADT^A08/A40 messages in RAD_INT_MessageLog, idempotent on MSH-10. Does not change PAT_Patient.', 'Configuration');
GO

/* Defect fix: the viewer-token flag the service already enforces. */
IF NOT EXISTS (SELECT 1 FROM dbo.CORE_CFG_Parameters
               WHERE ParameterGroupName = 'Radiology'
                 AND ParameterName = 'Radiology.Integration.ViewerToken')
    INSERT INTO dbo.CORE_CFG_Parameters (ParameterGroupName, ParameterName, ParameterValue, ValueDataType, Description, ParameterType)
    VALUES ('Radiology', 'Radiology.Integration.ViewerToken', '0', 'bit',
            'Allows minting and redeeming study-scoped viewer tokens. Missing from RAD_INT_003; without this row the service reads the flag as off and tokens can never be issued.', 'Configuration');
GO

IF NOT EXISTS (SELECT 1 FROM dbo.RAD_INT_SchemaVersion WHERE ScriptName = N'RAD_INT_004_seed_integration_flags.sql')
BEGIN
    INSERT INTO dbo.RAD_INT_SchemaVersion (ScriptName, AppliedOn, AppliedBy)
    VALUES (N'RAD_INT_004_seed_integration_flags.sql', SYSUTCDATETIME(), SUSER_SNAME());
END;
GO

PRINT 'RAD_INT_004_seed_integration_flags.sql: applied (idempotent — existing flag values are never overwritten).';
GO
