/* =====================================================================================
   RAD_INT_008_seed_dead_letter_flag.sql
   -------------------------------------------------------------------------------------
   Radiology interoperability — the dead-letter flag (Phase 4, replayability).

   `Radiology.Integration.DeadLetter` gates parking a refused message and replaying one.
   It is separate from the transport flags on purpose: a site may accept the ADT and result
   feeds while still refusing to let anyone replay a message by hand, until a runbook and a
   named operator exist. Replay writes clinical records through the same path as intake.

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
    THROW 51024, 'RAD_INT_008: CORE_CFG_Parameters is missing; apply the base schema first.', 1;
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.CORE_CFG_Parameters
               WHERE ParameterGroupName = N'Radiology'
                 AND ParameterName = N'Radiology.Integration.DeadLetter')
BEGIN
    INSERT INTO dbo.CORE_CFG_Parameters
        (ParameterGroupName, ParameterName, ParameterValue, ValueDataType, Description, ParameterType)
    VALUES
        (N'Radiology',
         N'Radiology.Integration.DeadLetter',
         N'0',
         N'bit',
         N'Park refused HL7 messages and allow an operator to replay them. 0 = refused messages are not kept.',
         N'Integration');
END
GO
