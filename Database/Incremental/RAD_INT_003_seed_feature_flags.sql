/* =====================================================================================
   RAD_INT_003_seed_feature_flags.sql
   -------------------------------------------------------------------------------------
   Radiology interoperability — place the `CORE_CFG_Parameters` flags (plan §9.1, task 6 of
   the hand-off backlog).

   Target database : the EMR database (the `CORE_CFG_Parameters` table lives there).
   Contract        : ADDITIVE ROWS ONLY, and every one of them is 0 (off). The script never
                     updates or deletes an existing parameter, so re-running it after an
                     operator has switched a flag on does not switch it back.

   Why flags at all: rule 2 of the interoperability guide — every new path is gated by a
   configuration value in the `Radiology` group so a release is rolled back by flipping a
   flag, not by reverting code. A missing row is treated as "off" by the service, so this
   script is a convenience for administrators, not a prerequisite for safety.

   Column types are taken from the deployed schema: ParameterGroupName varchar(100),
   ParameterName varchar(200), ParameterValue nvarchar(4000).
   ===================================================================================== */

SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

IF DB_NAME() IN ('master', 'msdb', 'model', 'tempdb')
BEGIN
    THROW 51000, 'RAD_INT_003: run this script against the EMR database, not against a system database.', 1;
END;
GO

IF OBJECT_ID('dbo.CORE_CFG_Parameters', 'U') IS NULL
BEGIN
    THROW 51001, 'RAD_INT_003: CORE_CFG_Parameters is missing — this is not the EMR database.', 1;
END;
GO

IF OBJECT_ID('dbo.RAD_INT_SchemaVersion', 'U') IS NULL
BEGIN
    THROW 51002, 'RAD_INT_003: run RAD_INT_001_tables.sql first.', 1;
END;
GO

/* Master switch */
IF NOT EXISTS (SELECT 1 FROM dbo.CORE_CFG_Parameters WHERE ParameterGroupName = 'Radiology' AND ParameterName = 'Radiology.Integration.Enabled')
    INSERT INTO dbo.CORE_CFG_Parameters (ParameterGroupName, ParameterName, ParameterValue, ValueDataType, Description, ParameterType)
    VALUES ('Radiology', 'Radiology.Integration.Enabled', '0', 'bit',
            'Master switch for the radiology interoperability surface. Off = every /api/Integration/Radiology call is refused and nothing is written.', 'Configuration');
GO

/* Study registration (RIG -> EMR) */
IF NOT EXISTS (SELECT 1 FROM dbo.CORE_CFG_Parameters WHERE ParameterGroupName = 'Radiology' AND ParameterName = 'Radiology.Integration.StudyRegistration')
    INSERT INTO dbo.CORE_CFG_Parameters (ParameterGroupName, ParameterName, ParameterValue, ValueDataType, Description, ParameterType)
    VALUES ('Radiology', 'Radiology.Integration.StudyRegistration', '0', 'bit',
            'Allows POST /api/Integration/Radiology/studies (study index registration, idempotent on StudyInstanceUID).', 'Configuration');
GO

/* Study index read */
IF NOT EXISTS (SELECT 1 FROM dbo.CORE_CFG_Parameters WHERE ParameterGroupName = 'Radiology' AND ParameterName = 'Radiology.Integration.StudyIndexRead')
    INSERT INTO dbo.CORE_CFG_Parameters (ParameterGroupName, ParameterName, ParameterValue, ValueDataType, Description, ParameterType)
    VALUES ('Radiology', 'Radiology.Integration.StudyIndexRead', '0', 'bit',
            'Allows GET /api/Integration/Radiology/studies/{studyInstanceUid} and the index-backed study list.', 'Configuration');
GO

/* Unmatched queue */
IF NOT EXISTS (SELECT 1 FROM dbo.CORE_CFG_Parameters WHERE ParameterGroupName = 'Radiology' AND ParameterName = 'Radiology.Integration.UnmatchedQueue')
    INSERT INTO dbo.CORE_CFG_Parameters (ParameterGroupName, ParameterName, ParameterValue, ValueDataType, Description, ParameterType)
    VALUES ('Radiology', 'Radiology.Integration.UnmatchedQueue', '0', 'bit',
            'Allows the unmatched-study worklist and the manual link action (GET/PUT /api/RadiologyIntegration/unmatched).', 'Configuration');
GO

/* Workflow state read */
IF NOT EXISTS (SELECT 1 FROM dbo.CORE_CFG_Parameters WHERE ParameterGroupName = 'Radiology' AND ParameterName = 'Radiology.Integration.WorkflowState')
    INSERT INTO dbo.CORE_CFG_Parameters (ParameterGroupName, ParameterName, ParameterValue, ValueDataType, Description, ParameterType)
    VALUES ('Radiology', 'Radiology.Integration.WorkflowState', '0', 'bit',
            'Allows the workflow state/history read used by the operator screen.', 'Configuration');
GO

IF NOT EXISTS (SELECT 1 FROM dbo.RAD_INT_SchemaVersion WHERE ScriptName = N'RAD_INT_003_seed_feature_flags.sql')
BEGIN
    INSERT INTO dbo.RAD_INT_SchemaVersion (ScriptName, AppliedOn, AppliedBy)
    VALUES (N'RAD_INT_003_seed_feature_flags.sql', SYSUTCDATETIME(), SUSER_SNAME());
END;
GO

PRINT 'RAD_INT_003_seed_feature_flags.sql: applied (idempotent — existing flag values are never overwritten).';
GO
