/* =====================================================================================
   RAD_INT_005_seed_result_delivery_flag.sql
   -------------------------------------------------------------------------------------
   Radiology interoperability — the outbound result-delivery flag (Phase 4, sender half).

   `Radiology.Integration.ResultDelivery` gates the four outbox endpoints the gateway uses to
   deliver ORU^R01 to the RIS/HIS: enqueue, list, report outcome and replay.

   Why it is a separate flag from AdtUpdates: the two directions fail differently. An inbound feed
   that is refused costs an acknowledgement. An outbound one that is refused leaves a result
   undelivered while the report already reads as final in the EMR — a site may well want the
   inbound feed on and the outbound path off until the RIS interface is signed off.

   Why a new script rather than editing RAD_INT_003: incremental scripts are the convention this
   repository adopted (DT-4), and 003 has already been applied in environments.

   Contract        : additive row only, value `0` (off). An existing value is never overwritten.

   Target database : the EMR database (the `CORE_CFG_Parameters` table lives there).
   ===================================================================================== */

SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

IF DB_NAME() IN ('master', 'msdb', 'model', 'tempdb')
BEGIN
    THROW 51020, 'RAD_INT_005: run this script against the EMR database, not against a system database.', 1;
END;
GO

IF OBJECT_ID('dbo.CORE_CFG_Parameters', 'U') IS NULL
BEGIN
    THROW 51021, 'RAD_INT_005: CORE_CFG_Parameters is missing — this is not the EMR database.', 1;
END;
GO

IF OBJECT_ID('dbo.RAD_INT_Outbox', 'U') IS NULL
BEGIN
    THROW 51022, 'RAD_INT_005: run RAD_INT_001_tables.sql first (RAD_INT_Outbox is missing).', 1;
END;
GO

/* Phase 4: outbound result delivery (ORU^R01 out). */
IF NOT EXISTS (SELECT 1 FROM dbo.CORE_CFG_Parameters
               WHERE ParameterGroupName = 'Radiology'
                 AND ParameterName = 'Radiology.Integration.ResultDelivery')
    INSERT INTO dbo.CORE_CFG_Parameters (ParameterGroupName, ParameterName, ParameterValue, ValueDataType, Description, ParameterType)
    VALUES ('Radiology', 'Radiology.Integration.ResultDelivery', '0', 'bit',
            'Allows the outbox endpoints used for outbound ORU^R01 delivery: POST/GET /api/Integration/Radiology/outbox, POST /outbox/{id}/outcome and POST /outbox/{id}/requeue. Gates queueing, delivery reporting and replay; nothing is sent by the EMR itself.', 'Configuration');
GO

IF NOT EXISTS (SELECT 1 FROM dbo.RAD_INT_SchemaVersion WHERE ScriptName = N'RAD_INT_005_seed_result_delivery_flag.sql')
BEGIN
    INSERT INTO dbo.RAD_INT_SchemaVersion (ScriptName, AppliedOn, AppliedBy)
    VALUES (N'RAD_INT_005_seed_result_delivery_flag.sql', SYSUTCDATETIME(), SUSER_SNAME());
END;
GO

PRINT 'RAD_INT_005_seed_result_delivery_flag.sql: applied (idempotent — an existing flag value is never overwritten).';
GO
