using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;
using DanpheEMR.Contracts.Radiology;
using DanpheEMR.RadiologyIntegration;

namespace DanpheEMR.RadiologyIntegration.SmokeTest
{
    /// <summary>
    /// Exercises <see cref="RadiologyIntegrationService"/> against a real database so the EF6 model,
    /// the incremental DDL and the documented behaviour are proven together.
    /// </summary>
    /// <remarks>
    /// Prints one PASS/FAIL line per check and exits non-zero on any failure, so it can be used as a
    /// manual gate. Target a scratch database; never a hospital database.
    /// </remarks>
    internal static class Program
    {
        private const string StudyUidMatched = "9.9.9.1.20260101.1";
        private const string StudyUidUnmatched = "9.9.9.1.20260101.2";
        private const int RequisitionId = 1;

        /// <summary>The local date the worklist fixture is scheduled on.</summary>
        private static readonly DateTime WorklistDay = new DateTime(2026, 12, 21);

        private static int _failures;
        private static int _checks;

        private static int Main(string[] args)
        {
            string connectionString = args.Length > 0
                ? args[0]
                : @"Server=.\SQLEXPRESS;Database=DampheRadIntTest;Integrated Security=True;TrustServerCertificate=True";

            Console.WriteLine("Radiology integration smoke test");
            Console.WriteLine("Target: " + RedactConnectionString(connectionString));
            Console.WriteLine();

            try
            {
                PrepareFixtures(connectionString);

                RadiologyIntegrationService service = new RadiologyIntegrationService(connectionString, false);

                CheckFlags(service);

                StudyRegistrationResultDto matched = service.RegisterStudy(MatchedStudy(), RadiologyActor.Service("radiology-gateway"));
                Check("matched study is created", matched.Created, "Created=" + matched.Created);
                Check("matched study is linked", matched.Matched, "Matched=" + matched.Matched);
                Check("matched study gets the derived accession", AccessionOf(service, StudyUidMatched) == "RAD-00000001",
                    "Accession=" + AccessionOf(service, StudyUidMatched));
                Check("link source is MWL when the requisition came from the worklist",
                    matched.LinkSource == RadiologyConstants.LinkSourceMwl, "LinkSource=" + matched.LinkSource);

                StudyRegistrationResultDto replay = service.RegisterStudy(MatchedStudy(seriesCount: 3), RadiologyActor.Service("radiology-gateway"));
                Check("replay is idempotent on StudyInstanceUID", !replay.Created && replay.StudyIndexId == matched.StudyIndexId,
                    "Created=" + replay.Created + ", StudyIndexId=" + replay.StudyIndexId + " vs " + matched.StudyIndexId);
                Check("replay reconciles series count", SeriesCountOf(service, StudyUidMatched) == 3,
                    "SeriesCount=" + SeriesCountOf(service, StudyUidMatched));

                StudyRegistrationResultDto unmatched = service.RegisterStudy(UnmatchedStudy(), RadiologyActor.Service("radiology-gateway"));
                Check("study without patient identity is not matched", !unmatched.Matched, "Matched=" + unmatched.Matched);
                Check("unmatched study is queued", unmatched.UnmatchedId.HasValue, "UnmatchedId=" + unmatched.UnmatchedId);

                IList<UnmatchedStudyDto> queue = service.GetUnmatched(50);
                Check("worklist shows the queued study",
                    queue.Any(u => u.StudyInstanceUID == StudyUidUnmatched),
                    "QueueCount=" + queue.Count);

                StudyRegistrationResultDto linked = service.LinkUnmatched(
                    unmatched.UnmatchedId.Value,
                    new UnmatchedLinkRequestDto
                    {
                        PatientId = "P-SMOKE-1",
                        ImagingRequisitionId = RequisitionId,
                        Reason = "smoke test: identity confirmed on the request form"
                    },
                    RadiologyActor.User(999, "smoke-test"));

                Check("manual link resolves the entry", linked.Matched, "Matched=" + linked.Matched);
                Check("resolved entry leaves the worklist",
                    !service.GetUnmatched(50).Any(u => u.StudyInstanceUID == StudyUidUnmatched),
                    "still present");

                WorkflowStateDto state = service.GetWorkflowState(RequisitionId);
                Check("workflow history is written", state.Events.Count >= 2, "Events=" + state.Events.Count);
                Check("latest state is STUDY_LINKED", state.CurrentState == "STUDY_LINKED", "State=" + state.CurrentState);
                Check("workflow actor type is recorded",
                    state.Events.Any(e => e.ActorType == RadiologyConstants.ActorTypeInterface)
                    && state.Events.Any(e => e.ActorType == RadiologyConstants.ActorTypeUser),
                    "types=" + string.Join(",", state.Events.Select(e => e.ActorType).Distinct()));

                // Phase 4: an ADT message is recorded in the interface log, not applied to PAT_Patient.
                AdtResultDto adt = service.RecordAdt(AdtMessage("SMOKE-ADT-0001"), RadiologyActor.Service("radiology-gateway"));
                Check("ADT message is recorded", adt.Accepted && !adt.Duplicate,
                    "Accepted=" + adt.Accepted + ", Duplicate=" + adt.Duplicate);
                Check("ADT record carries a message log id", adt.MessageLogId.HasValue, "MessageLogId=" + adt.MessageLogId);
                Check("ADT first sight is RECEIVED", adt.Status == "RECEIVED", "Status=" + adt.Status);
                Check("ADT response states demographics were not changed",
                    (adt.Message ?? string.Empty).IndexOf("not changed", StringComparison.OrdinalIgnoreCase) >= 0,
                    adt.Message);

                AdtResultDto adtReplay = service.RecordAdt(AdtMessage("SMOKE-ADT-0001"), RadiologyActor.Service("radiology-gateway"));
                Check("ADT replay is a duplicate", adtReplay.Duplicate, "Duplicate=" + adtReplay.Duplicate);
                Check("ADT replay reuses the same row", adtReplay.MessageLogId == adt.MessageLogId,
                    adtReplay.MessageLogId + " vs " + adt.MessageLogId);
                Check("ADT is logged as inbound HL7",
                    MessageLogProtocolOf(connectionString, "SMOKE-ADT-0001") == "HL7v2",
                    "Protocol=" + MessageLogProtocolOf(connectionString, "SMOKE-ADT-0001"));

                // Phase 4, outbound: the EMR queues a result, hands it to the sender, and then keeps
                // the delivery state that the sender reports back.
                ResultDeliveryDto result = ResultFor("SMOKE-ORU-0001");
                OutboxEnqueueResultDto queued = service.EnqueueResult(result, "RIS", RadiologyActor.Service("radiology-gateway"));
                Check("result is queued for delivery", !queued.Duplicate && queued.State == RadiologyConstants.OutboxStatePending,
                    "Duplicate=" + queued.Duplicate + ", State=" + queued.State);
                Check("queued result gets a row", queued.OutboxId > 0, "OutboxId=" + queued.OutboxId);

                OutboxEnqueueResultDto requeued = service.EnqueueResult(result, "RIS", RadiologyActor.Service("radiology-gateway"));
                Check("re-signing the same version does not queue it twice",
                    requeued.Duplicate && requeued.OutboxId == queued.OutboxId,
                    "Duplicate=" + requeued.Duplicate + ", " + requeued.OutboxId + " vs " + queued.OutboxId);

                IList<OutboxItemDto> due = service.ListOutbox(20, DateTime.UtcNow);
                OutboxItemDto mine = due.FirstOrDefault(i => i.OutboxId == queued.OutboxId);
                Check("queued result is due immediately", mine != null, "due=" + due.Count);
                Check("outbox row carries its payload type", mine != null && mine.PayloadType == "ORU_R01",
                    "PayloadType=" + (mine == null ? "(null)" : mine.PayloadType));
                Check("outbox row payload states the report status",
                    mine != null && (mine.PayloadJson ?? string.Empty).IndexOf("\"ReportStatus\":\"F\"", StringComparison.Ordinal) >= 0,
                    "payload length=" + (mine == null || mine.PayloadJson == null ? 0 : mine.PayloadJson.Length));

                if (mine != null)
                {
                    OutboxOutcomeResultDto retry = service.ReportOutboxOutcome(
                        new OutboxOutcomeDto { OutboxId = mine.OutboxId, State = "RETRY", AckCode = "AE", Error = "OBR-4 unknown" },
                        RadiologyActor.Service("radiology-gateway"));

                    Check("a refused attempt leaves the row PENDING", retry.State == RadiologyConstants.OutboxStatePending,
                        "State=" + retry.State);
                    Check("a refused attempt is scheduled, not immediate", retry.NextAttemptOn > DateTime.UtcNow.AddSeconds(30),
                        "NextAttemptOn=" + retry.NextAttemptOn);
                    Check("the refusal reason is kept, with the peer code",
                        RetryErrorOf(connectionString, mine.OutboxId) != null
                        && RetryErrorOf(connectionString, mine.OutboxId).IndexOf("AE", StringComparison.Ordinal) >= 0,
                        "LastError=" + RetryErrorOf(connectionString, mine.OutboxId));

                    Check("a scheduled row is no longer due",
                        service.ListOutbox(20, DateTime.UtcNow).All(i => i.OutboxId != mine.OutboxId),
                        "still due");

                    OutboxOutcomeResultDto dead = service.ReportOutboxOutcome(
                        new OutboxOutcomeDto { OutboxId = mine.OutboxId, State = "DEAD_LETTER", AckCode = "AE", Error = "retries exhausted" },
                        RadiologyActor.Service("radiology-gateway"));

                    Check("exhausted retries dead-letter the row", dead.State == RadiologyConstants.OutboxStateDeadLettered,
                        "State=" + dead.State);
                    Check("a dead-lettered row has no next attempt", dead.NextAttemptOn == null,
                        "NextAttemptOn=" + dead.NextAttemptOn);

                    OutboxOutcomeResultDto replayed = service.RequeueOutbox(mine.OutboxId, RadiologyActor.User(1, "smoke-operator"));
                    Check("an operator can replay a dead letter", replayed.State == RadiologyConstants.OutboxStatePending,
                        "State=" + replayed.State);

                    OutboxOutcomeResultDto sent = service.ReportOutboxOutcome(
                        new OutboxOutcomeDto { OutboxId = mine.OutboxId, State = "SENT", AckCode = "AA" },
                        RadiologyActor.Service("radiology-gateway"));
                    Check("an acknowledged result is SENT", sent.State == RadiologyConstants.OutboxStateSent,
                        "State=" + sent.State);

                    OutboxOutcomeResultDto late = service.ReportOutboxOutcome(
                        new OutboxOutcomeDto { OutboxId = mine.OutboxId, State = "RETRY", AckCode = "AE", Error = "late retry" },
                        RadiologyActor.Service("radiology-gateway"));
                    Check("a delivered result cannot be reopened by a late report",
                        late.State == RadiologyConstants.OutboxStateSent,
                        "State=" + late.State);

                    bool refused = false;
                    try
                    {
                        service.RequeueOutbox(mine.OutboxId, RadiologyActor.User(1, "smoke-operator"));
                    }
                    catch (RadiologyIntegrationValidationException)
                    {
                        refused = true;
                    }

                    Check("a delivered result cannot be replayed", refused, "requeue did not refuse");
                }

                // Phase 4b: an external result becomes a revision against its order, never an overwrite.
                RadiologyActor gateway = RadiologyActor.Service("radiology-gateway");

                ReportIntakeResultDto first = service.RecordReport(ReportFor("RAD-00000001", "SMOKE-ORU-1", "Initial read."), gateway);
                Check("external report is recorded as revision 1",
                    !first.Duplicate && first.RevisionNumber == 1 && first.ImagingRequisitionId == RequisitionId,
                    first.Message);

                Check("the first result appears in the legacy report row as pending",
                    LegacyReportText(connectionString, RequisitionId) == "Initial read."
                        && LegacyOrderStatus(connectionString, RequisitionId) == "pending",
                    "legacy row created by the projection");

                ReportIntakeResultDto retried = service.RecordReport(ReportFor("RAD-00000001", "SMOKE-ORU-1", "Initial read."), gateway);
                Check("a retried result is idempotent on its control id",
                    retried.Duplicate && retried.InboundReportId == first.InboundReportId,
                    retried.Message);

                ReportIntakeResultDto corrected = service.RecordReport(ReportFor("RAD-00000001", "SMOKE-ORU-2", "Corrected: small effusion."), gateway);
                Check("a corrected result becomes the next revision",
                    !corrected.Duplicate && corrected.RevisionNumber == 2,
                    corrected.Message);


                Check("a correction updates the unsigned legacy row",
                    LegacyReportText(connectionString, RequisitionId) == "Corrected: small effusion.",
                    "unsigned row replaced");

                SetLegacyReportFinal(connectionString, RequisitionId);

                ReportIntakeResultDto afterSign = service.RecordReport(ReportFor("RAD-00000001", "SMOKE-ORU-5", "Third opinion."), gateway);
                Check("a signed report is never overwritten by an external result",
                    LegacyReportText(connectionString, RequisitionId) == "Corrected: small effusion."
                        && afterSign.Message.IndexOf("left untouched", StringComparison.OrdinalIgnoreCase) >= 0,
                    afterSign.Message);

                bool refusedUnknownOrder;
                try
                {
                    service.RecordReport(ReportFor("RAD-00099999", "SMOKE-ORU-3", "Body."), gateway);
                    refusedUnknownOrder = false;
                }
                catch (RadiologyIntegrationValidationException)
                {
                    refusedUnknownOrder = true;
                }

                Check("a result for an order that does not exist is refused", refusedUnknownOrder, "no row written");

                bool refusedEmptyBody;
                try
                {
                    service.RecordReport(ReportFor("RAD-00000001", "SMOKE-ORU-4", "   "), gateway);
                    refusedEmptyBody = false;
                }
                catch (RadiologyIntegrationValidationException)
                {
                    refusedEmptyBody = true;
                }

                Check("a result with no body is refused", refusedEmptyBody, "no empty report stored");

                // Phase 4, replayability: a refused message is parked once and can be replayed by name.
                DeadLetterDto parked = service.RecordDeadLetter(
                    new DeadLetterDto { Source = "SMOKE", PayloadRef = "deadletter/smoke-refusal-1.hl7", Reason = "test refusal" },
                    gateway);
                Check("a refused message can be parked", parked.DeadLetterId > 0 && parked.ReplayedOn == null, parked.PayloadRef);

                DeadLetterDto sameAgain = service.RecordDeadLetter(
                    new DeadLetterDto { Source = "SMOKE", PayloadRef = "deadletter/smoke-refusal-1.hl7", Reason = "test refusal" },
                    gateway);
                Check("parking the same reference twice returns the same row",
                    sameAgain.DeadLetterId == parked.DeadLetterId, "idempotent on the content-addressed reference");

                IList<DeadLetterDto> parkedList = service.ListDeadLetters(false, 50);
                Check("parked messages are listed for an operator",
                    parkedList.Any(row => row.DeadLetterId == parked.DeadLetterId), parkedList.Count + " unreplayed");

                DeadLetterResultDto deadLetterReplay = service.MarkDeadLetterReplayed(parked.DeadLetterId, "smoke-operator", gateway);
                Check("a replay is recorded against the operator's name", deadLetterReplay.Replayed, deadLetterReplay.Message);

                DeadLetterResultDto replayedTwice = service.MarkDeadLetterReplayed(parked.DeadLetterId, "smoke-operator", gateway);
                Check("replaying twice does not overwrite the first record", !replayedTwice.Replayed, replayedTwice.Message);

                // Phase 5: the modality worklist reads the requisition table the legacy screens write.
                CheckWorklist(connectionString, service);

                // Phase 3: the list a radiologist searches before opening a study.
                CheckStudySearch(connectionString, service);

                // Phase 3: priors beside the study, and the legacy viewer link shape.
                CheckPriorsAndLegacyLinks(connectionString, service);

                IntegrationHealthDto health = service.GetHealth();
                Check("health reports a reachable database", health.DatabaseReachable, string.Join("; ", health.Notes));
                Check("health counts the indexed studies", health.StudyCount >= 2, "StudyCount=" + health.StudyCount);
                Check("health reports the master flag as on", health.IntegrationEnabled, "IntegrationEnabled=" + health.IntegrationEnabled);

                ExpectFlagOffRefusal(connectionString, service);

                ExpectValidationRefusal(service);
            }
            catch (Exception ex)
            {
                _failures++;
                Console.WriteLine("FAIL  unexpected exception: " + ex.GetType().Name + ": " + ex.Message);
                Console.WriteLine(ex.StackTrace);
            }
            finally
            {
                Cleanup(connectionString);
            }

            Console.WriteLine();
            Console.WriteLine(_failures == 0
                ? "RESULT: PASS (" + _checks + " checks)"
                : "RESULT: FAIL (" + _failures + " of " + _checks + " checks failed)");

            return _failures == 0 ? 0 : 1;
        }

        // ------------------------------------------------------------------------------------

        private static void CheckFlags(RadiologyIntegrationService service)
        {
            foreach (string flag in RadiologyFlagKeys.All)
            {
                Check("flag is on: " + flag, service.IsEnabled(flag), "reported off");
            }
        }

        private static void ExpectFlagOffRefusal(string connectionString, RadiologyIntegrationService service)
        {
            Execute(connectionString, "UPDATE dbo.CORE_CFG_Parameters SET ParameterValue = '0' WHERE ParameterGroupName = 'Radiology'");

            try
            {
                // A new service instance: the flag cache is per request by design.
                new RadiologyIntegrationService(connectionString, false)
                    .RegisterStudy(MatchedStudy(), RadiologyActor.Service("radiology-gateway"));
                Check("flag off refuses registration", false, "no exception thrown");
            }
            catch (RadiologyIntegrationDisabledException ex)
            {
                Check("flag off refuses registration", ex.FlagKey == RadiologyFlagKeys.IntegrationEnabled,
                    "FlagKey=" + ex.FlagKey);
            }
            finally
            {
                Execute(connectionString, "UPDATE dbo.CORE_CFG_Parameters SET ParameterValue = '1' WHERE ParameterGroupName = 'Radiology'");
            }
        }

        private static void ExpectValidationRefusal(RadiologyIntegrationService service)
        {
            try
            {
                service.RegisterStudy(new StudyRegistrationDto { StudyInstanceUID = "not-a-uid" }, RadiologyActor.System());
                Check("invalid UID is rejected", false, "no exception thrown");
            }
            catch (RadiologyIntegrationValidationException)
            {
                Check("invalid UID is rejected", true);
            }
        }

        /// <summary>
        /// An ADT^A08 as the gateway would map it off the wire. The patient id deliberately matches the
        /// study fixture, so a future demographic-write path would have something real to correlate.
        /// </summary>
        private static AdtMessageDto AdtMessage(string controlId)
        {
            return new AdtMessageDto
            {
                ControlId = controlId,
                MessageType = "ADT^A08",
                VersionId = "2.5.1",
                SendingApplication = "HIS",
                SendingFacility = "DANPHE_HOSPITAL",
                PatientId = "P-SMOKE-1",
                PatientIdIssuer = "DANPHE",
                PatientName = "DOE^JOHN",
                BirthDate = "19800101",
                Sex = "M",
                ReceivedOn = DateTime.UtcNow,
                PayloadRef = "smoke://hl7/" + controlId + ".hl7"
            };
        }

        /// <summary>Reads back the protocol recorded for a control id, to prove the row reached the table.</summary>
        private static string MessageLogProtocolOf(string connectionString, string controlId)
        {
            using (SqlConnection connection = new SqlConnection(connectionString))
            {
                connection.Open();

                using (SqlCommand command = new SqlCommand(
                    "SELECT TOP 1 Protocol FROM dbo.RAD_INT_MessageLog WHERE ControlId = @controlId ORDER BY MessageLogId DESC",
                    connection))
                {
                    command.Parameters.AddWithValue("@controlId", controlId);
                    object value = command.ExecuteScalar();
                    return value == null || value == DBNull.Value ? null : Convert.ToString(value);
                }
            }
        }

        /// <summary>
        /// An ORU^R01 payload as the EMR would queue it: plain values, a final status, one observation.
        /// </summary>
        private static ResultDeliveryDto ResultFor(string accession)
        {
            return new ResultDeliveryDto
            {
                AccessionNumber = accession,
                StudyInstanceUID = "9.9.9.8",
                PatientId = "P-SMOKE-1",
                PatientIdIssuer = "SMOKE",
                PatientFamilyName = "Doe",
                PatientGivenName = "Jane",
                BirthDate = "19800101",
                Sex = "F",
                OrderingProviderFamilyName = "Smith",
                OrderingProviderGivenName = "Alan",
                ProcedureCode = "CT",
                ProcedureName = "CT Abdomen",
                ObservationDateTime = new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc),
                ReportStatus = "F",
                SignedOn = new DateTime(2026, 12, 20, 21, 45, 0, DateTimeKind.Utc),
                PerformerFamilyName = "Rao",
                PerformerGivenName = "Meera",
                Observations = new List<ResultObservationDto>
                {
                    new ResultObservationDto
                    {
                        Identifier = "IMPRESSION",
                        Text = "Impression",
                        ValueType = "TX",
                        Value = "No acute abnormality."
                    }
                }
            };
        }

        /// <summary>Reads back the stored failure text, to prove the reason reached the row.</summary>
        /// <summary>Reads the legacy report text the radiology screens would show.</summary>
        private static string LegacyReportText(string connectionString, int requisitionId)
            => LegacyScalar(connectionString, "SELECT ReportText FROM dbo.RAD_PatientImagingReport WHERE ImagingRequisitionId = " + requisitionId);

        /// <summary>Reads the legacy report status.</summary>
        private static string LegacyOrderStatus(string connectionString, int requisitionId)
            => LegacyScalar(connectionString, "SELECT OrderStatus FROM dbo.RAD_PatientImagingReport WHERE ImagingRequisitionId = " + requisitionId);

        /// <summary>Marks the legacy report signed, as a radiologist's sign-off would.</summary>
        private static void SetLegacyReportFinal(string connectionString, int requisitionId)
        {
            using (SqlConnection connection = new SqlConnection(connectionString))
            {
                connection.Open();
                using (SqlCommand command = new SqlCommand(
                    "UPDATE dbo.RAD_PatientImagingReport SET OrderStatus = 'final' WHERE ImagingRequisitionId = " + requisitionId,
                    connection))
                {
                    command.ExecuteNonQuery();
                }
            }
        }

        private static string LegacyScalar(string connectionString, string sql)
        {
            using (SqlConnection connection = new SqlConnection(connectionString))
            {
                connection.Open();
                using (SqlCommand command = new SqlCommand(sql, connection))
                {
                    object value = command.ExecuteScalar();
                    return value == null || value == DBNull.Value ? null : Convert.ToString(value);
                }
            }
        }
        private static string RetryErrorOf(string connectionString, long outboxId)
        {
            using (SqlConnection connection = new SqlConnection(connectionString))
            {
                connection.Open();

                using (SqlCommand command = new SqlCommand(
                    "SELECT LastError FROM dbo.RAD_INT_Outbox WHERE OutboxId = @outboxId",
                    connection))
                {
                    command.Parameters.AddWithValue("@outboxId", outboxId);
                    object value = command.ExecuteScalar();
                    return value == null || value == DBNull.Value ? null : Convert.ToString(value);
                }
            }
        }

        /// <summary>
        /// An inbound ORU^R01 payload as the gateway would hand it over: text body, status as the RIS
        /// asserted it (P for preliminary - the EMR owns the signature), and the MSH-10 that dedupes it.
        /// </summary>
        private static ReportIntakeDto ReportFor(string accession, string controlId, string text)
        {
            return new ReportIntakeDto
            {
                AccessionNumber = accession,
                StudyInstanceUID = "9.9.9.9",
                ReportStatus = "P",
                ReportText = text,
                SignedOn = new DateTime(2026, 12, 21, 9, 0, 0, DateTimeKind.Utc),
                SourceControlId = controlId,
                SourceApplication = "SMOKE_RIS",
                SourceFacility = "SMOKE"
            };
        }
        private static StudyRegistrationDto MatchedStudy(int seriesCount = 1)
        {
            return new StudyRegistrationDto
            {
                StudyInstanceUID = StudyUidMatched,
                PatientId = "P-SMOKE-1",
                PatientIdIssuer = "SMOKE",
                PatientName = "Test^Patient",
                PatientVisitId = null,
                ImagingRequisitionId = RequisitionId,
                Modality = "CT",
                StudyDate = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Local),
                StudyDescription = "Smoke test CT",
                SeriesCount = seriesCount,
                InstanceCount = 2,
                StorageBackend = RadiologyConstants.StorageBackendPacs,
                PacsAeTitle = "SMOKEPACS",
                SourceAeTitle = "SMOKECT",
                CorrelationId = Guid.NewGuid().ToString("N")
            };
        }

        private static StudyRegistrationDto UnmatchedStudy()
        {
            return new StudyRegistrationDto
            {
                StudyInstanceUID = StudyUidUnmatched,
                // No patient id and no resolvable accession: the study must land in the worklist.
                AccessionNumber = "UNKNOWN-ACCESSION",
                PatientName = "Orphan^Study",
                Modality = "CR",
                StudyDate = new DateTime(2026, 1, 1, 11, 0, 0, DateTimeKind.Local),
                StorageBackend = RadiologyConstants.StorageBackendPacs,
                PacsAeTitle = "SMOKEPACS",
                SourceAeTitle = "SMOKECR",
                CorrelationId = Guid.NewGuid().ToString("N")
            };
        }

        private static string AccessionOf(RadiologyIntegrationService service, string studyUid)
        {
            StudyIndexDto study = service.GetStudy(studyUid);
            return study == null ? "(missing)" : study.AccessionNumber;
        }

        private static int? SeriesCountOf(RadiologyIntegrationService service, string studyUid)
        {
            StudyIndexDto study = service.GetStudy(studyUid);
            return study == null ? null : study.SeriesCount;
        }

        private static void PrepareFixtures(string connectionString)
        {
            // Remove any residue from an interrupted earlier run first: Cleanup also switches the
            // flags off, so it must run before they are turned on here.
            Cleanup(connectionString);

            // Flags on, so the gated paths can be exercised.
            Execute(connectionString, "UPDATE dbo.CORE_CFG_Parameters SET ParameterValue = '1' WHERE ParameterGroupName = 'Radiology'");

            // A requisition the study can be linked to. Guarded, and only valid on a schema where
            // RAD_PatientImagingRequisition has at least these two columns (the scratch database).
            Execute(connectionString,
                "IF NOT EXISTS (SELECT 1 FROM dbo.RAD_PatientImagingRequisition WHERE ImagingRequisitionId = " + RequisitionId + ") " +
                "INSERT INTO dbo.RAD_PatientImagingRequisition (ImagingRequisitionId, PatientId) VALUES (" + RequisitionId + ", 1)");

            PrepareWorklistFixtures(connectionString);
        }

        /// <summary>
        /// Brings the scratch database up to the column contract the worklist query reads.
        /// </summary>
        /// <remarks>
        /// The scratch database was created for earlier slices and carries a reduced requisition table
        /// and no <c>PAT_Patient</c>. The columns are added explicitly rather than copied wholesale so
        /// the harness documents exactly what the query depends on; the real database already has them.
        /// </remarks>
        private static void PrepareWorklistFixtures(string connectionString)
        {
            string[] columns =
            {
                "ImagingDate datetime NULL",
                "Urgency varchar(50) NULL",
                "PrescriberName varchar(100) NULL",
                "WardName varchar(50) NULL",
                "PatientVisitId int NULL",
                "ProcedureCode varchar(20) NULL",
                "IsActive bit NOT NULL CONSTRAINT DF_SmokeRadIsActive DEFAULT (1)",
                "IsScanned bit NULL",
                "BillCancelledOn datetime NULL"
            };

            foreach (string column in columns)
            {
                string name = column.Split(' ')[0];
                Execute(connectionString,
                    "IF COL_LENGTH('dbo.RAD_PatientImagingRequisition', '" + name + "') IS NULL " +
                    "ALTER TABLE dbo.RAD_PatientImagingRequisition ADD " + column);
            }

            Execute(connectionString,
                "IF OBJECT_ID('dbo.PAT_Patient', 'U') IS NULL " +
                "CREATE TABLE dbo.PAT_Patient (" +
                " PatientId int NOT NULL PRIMARY KEY, PatientCode varchar(50) NULL," +
                " FirstName varchar(100) NULL, MiddleName varchar(100) NULL, LastName varchar(100) NULL," +
                " Gender varchar(20) NULL, DateOfBirth datetime NULL)");

            Execute(connectionString,
                "IF NOT EXISTS (SELECT 1 FROM dbo.PAT_Patient WHERE PatientId = 1) " +
                "INSERT INTO dbo.PAT_Patient (PatientId, PatientCode, FirstName, LastName, Gender, DateOfBirth) " +
                "VALUES (1, '2505000001', 'Test', 'Friday', 'Male', '1980-01-01')");

            Execute(connectionString,
                "UPDATE dbo.RAD_PatientImagingRequisition SET" +
                " ImagingTypeName = 'CT-Sacan', ImagingItemName = 'CT SCAN', ProcedureCode = 'CT01'," +
                " ImagingDate = '2026-12-21 09:30:00', Urgency = 'normal', PrescriberName = 'House, Gregory'," +
                " WardName = 'OPD', PatientVisitId = 17, IsActive = 1, IsScanned = 0, BillCancelledOn = NULL" +
                " WHERE ImagingRequisitionId = " + RequisitionId);
        }

        private static void Cleanup(string connectionString)
        {
            Execute(connectionString,
                "DELETE FROM dbo.RAD_INT_WorkflowEvent WHERE ImagingRequisitionId = " + RequisitionId + ";" +
                "DELETE FROM dbo.RAD_INT_StudyLink WHERE StudyIndexId IN (SELECT StudyIndexId FROM dbo.RAD_INT_Study WHERE StudyInstanceUID LIKE '9.9.9.%');" +
                "DELETE FROM dbo.RAD_INT_UnmatchedStudy WHERE StudyInstanceUID LIKE '9.9.9.%';" +
                "DELETE FROM dbo.RAD_INT_Study WHERE StudyInstanceUID LIKE '9.9.9.%';" +
                "DELETE FROM dbo.RAD_INT_MessageLog WHERE ControlId LIKE 'SMOKE-ADT-%';" +
                "DELETE FROM dbo.RAD_INT_DeadLetter WHERE Source = 'SMOKE';" +
                "DELETE FROM dbo.RAD_INT_InboundReport WHERE SourceControlId LIKE 'SMOKE-ORU-%';" +
                "DELETE FROM dbo.RAD_PatientImagingReport WHERE ImagingRequisitionId = " + RequisitionId + ";" +
                "DELETE FROM dbo.RAD_INT_Outbox WHERE IdempotencyKey LIKE '%SMOKE-ORU%';" +
                "UPDATE dbo.CORE_CFG_Parameters SET ParameterValue = '0' WHERE ParameterGroupName = 'Radiology';");
        }

        /// <summary>
        /// Phase 5: a scheduled order becomes a worklist item, and the filters that protect a modality
        /// from a wrong answer are exercised against real SQL.
        /// </summary>
        private static void CheckWorklist(string connectionString, RadiologyIntegrationService service)
        {
            DateTime day = WorklistDay;

            WorklistResultDto all = service.ListWorklist(new WorklistQueryDto
            {
                FromDate = day,
                ToDate = day,
                Take = 50
            });

            WorklistItemDto item = all.Items.Count == 1 ? all.Items[0] : null;

            Check("a scheduled order appears on the worklist", item != null,
                all.Items.Count + " item(s)");

            Check("the worklist accession is derived from the requisition id",
                item != null && item.AccessionNumber == "RAD-00000001",
                item == null ? "(none)" : item.AccessionNumber);

            Check("the worklist derives the DICOM modality from the imaging-type name",
                item != null && item.Modality == "CT",
                item == null ? "(none)" : item.Modality + " from " + item.ImagingTypeName);

            Check("the worklist formats the patient name in DICOM order",
                item != null && item.PatientName == "Friday^Test",
                item == null ? "(none)" : item.PatientName);

            Check("the worklist carries the scheduled start and procedure",
                item != null && item.ScheduledStart == day.AddHours(9).AddMinutes(30)
                    && item.RequestedProcedureDescription == "CT SCAN"
                    && item.Priority == "ROUTINE",
                item == null ? "(none)" : item.ScheduledStart.ToString("u") + " / " + item.RequestedProcedureDescription);

            WorklistResultDto forCt = service.ListWorklist(new WorklistQueryDto { FromDate = day, ToDate = day, Modality = "CT" });
            WorklistResultDto forMr = service.ListWorklist(new WorklistQueryDto { FromDate = day, ToDate = day, Modality = "MR" });

            Check("a modality filter returns only its own exams",
                forCt.Items.Count == 1 && forMr.Items.Count == 0,
                "CT=" + forCt.Items.Count + ", MR=" + forMr.Items.Count);

            Execute(connectionString, "UPDATE dbo.RAD_PatientImagingRequisition SET IsScanned = 1 WHERE ImagingRequisitionId = " + RequisitionId);
            WorklistResultDto afterScan = service.ListWorklist(new WorklistQueryDto { FromDate = day, ToDate = day });
            Execute(connectionString, "UPDATE dbo.RAD_PatientImagingRequisition SET IsScanned = 0 WHERE ImagingRequisitionId = " + RequisitionId);

            Check("an exam already performed drops off the worklist", afterScan.Items.Count == 0,
                afterScan.Items.Count + " item(s) while scanned");

            Execute(connectionString, "UPDATE dbo.RAD_PatientImagingRequisition SET BillCancelledOn = GETDATE() WHERE ImagingRequisitionId = " + RequisitionId);
            WorklistResultDto afterCancel = service.ListWorklist(new WorklistQueryDto { FromDate = day, ToDate = day });
            Execute(connectionString, "UPDATE dbo.RAD_PatientImagingRequisition SET BillCancelledOn = NULL WHERE ImagingRequisitionId = " + RequisitionId);

            Check("a cancelled order drops off the worklist", afterCancel.Items.Count == 0,
                afterCancel.Items.Count + " item(s) while cancelled");

            // Both the type name and the procedure code have to fail before an order is unmapped: the
            // code is a documented fallback, so leaving it in place would prove nothing.
            Execute(connectionString, "UPDATE dbo.RAD_PatientImagingRequisition SET ImagingTypeName = 'UNCLASSIFIED STUDY', ProcedureCode = NULL WHERE ImagingRequisitionId = " + RequisitionId);
            WorklistResultDto unmapped = service.ListWorklist(new WorklistQueryDto { FromDate = day, ToDate = day });
            Execute(connectionString, "UPDATE dbo.RAD_PatientImagingRequisition SET ImagingTypeName = 'CT-Sacan', ProcedureCode = 'CT01' WHERE ImagingRequisitionId = " + RequisitionId);

            Check("an order with no derivable modality is excluded and counted",
                unmapped.Items.Count == 0 && unmapped.UnmappedModalityCount == 1,
                unmapped.Items.Count + " item(s), " + unmapped.UnmappedModalityCount + " unmapped");

            WorklistResultDto probe = service.ListWorklist(new WorklistQueryDto
            {
                FromDate = day,
                ToDate = day,
                AccessionNumber = "RAD-00009999"
            });

            Check("a probe for an order that does not exist is an empty list, not an error",
                probe.Items.Count == 0, probe.Items.Count + " item(s)");

            bool wideWindowRefused;
            try
            {
                service.ListWorklist(new WorklistQueryDto { FromDate = day.AddDays(-365), ToDate = day, });
                wideWindowRefused = false;
            }
            catch (RadiologyIntegrationValidationException)
            {
                wideWindowRefused = true;
            }

            Check("a year-wide worklist window is refused", wideWindowRefused, "no bounded-window refusal");

            Execute(connectionString,
                "UPDATE dbo.CORE_CFG_Parameters SET ParameterValue = '0' WHERE ParameterGroupName = 'Radiology' AND ParameterName = 'Radiology.Integration.Worklist'");

            bool worklistFlagRefused;
            try
            {
                new RadiologyIntegrationService(connectionString, false)
                    .ListWorklist(new WorklistQueryDto { FromDate = day, ToDate = day, Take = 10 });
                worklistFlagRefused = false;
            }
            catch (RadiologyIntegrationDisabledException ex)
            {
                worklistFlagRefused = ex.FlagKey == RadiologyFlagKeys.Worklist;
            }
            finally
            {
                Execute(connectionString,
                    "UPDATE dbo.CORE_CFG_Parameters SET ParameterValue = '1' WHERE ParameterGroupName = 'Radiology' AND ParameterName = 'Radiology.Integration.Worklist'");
            }

            Check("the worklist is refused when its flag is off", worklistFlagRefused, "flag-off did not refuse");
        }

        /// <summary>
        /// Phase 3: the study list that leads to the viewer. Row shapes are inserted directly rather than
        /// registered through the service, because what is under test here is the query — ordering,
        /// exactness of the filters, the half-open date window and the truncation flag.
        /// </summary>
        private static void CheckStudySearch(string connectionString, RadiologyIntegrationService service)
        {
            // 20260301 = 1 March 2026; written unambiguously so the check does not depend on the server's
            // date format. UIDs start 9.9.9. so Cleanup removes them.
            Execute(connectionString,
                "DELETE FROM dbo.RAD_INT_Study WHERE StudyInstanceUID LIKE '9.9.9.11.%';" +
                "INSERT INTO dbo.RAD_INT_Study (StudyInstanceUID, AccessionNumber, PatientId, StudyDate, StudyDateUtc," +
                " Modality, StudyDescription, SeriesCount, InstanceCount, StorageBackend, IsAvailable, CreatedOn) VALUES" +
                " ('9.9.9.11.1', 'RAD-00009001', 'P-SMOKE-SEARCH', '20260301 08:15:00', '20260301 08:15:00'," +
                "  'CT', 'CT HEAD', 2, 40, 'PACS', 1, GETUTCDATE())," +
                " ('9.9.9.11.2', 'RAD-00009002', 'P-SMOKE-SEARCH', '20260302 09:30:00', '20260302 09:30:00'," +
                "  'MR', 'MR BRAIN', 4, 120, 'PACS', 1, GETUTCDATE())," +
                " ('9.9.9.11.3', 'RAD-00009003', NULL, '20260303 10:45:00', '20260303 10:45:00'," +
                "  'CT', 'CT ABDOMEN', 1, 60, 'LOCAL', 0, GETUTCDATE());");

            StudySearchResultDto byPatient = service.SearchStudies(new StudySearchQueryDto { PatientId = "P-SMOKE-SEARCH" });

            Check("a search by patient returns that patient's studies", byPatient.Items.Count == 2,
                byPatient.Items.Count + " item(s)");

            Check("the study list is ordered newest first",
                byPatient.Items.Count == 2 && byPatient.Items[0].AccessionNumber == "RAD-00009002",
                byPatient.Items.Count == 0 ? "(none)" : byPatient.Items[0].AccessionNumber);

            StudySearchResultDto byType = service.SearchStudies(new StudySearchQueryDto { PatientId = "P-SMOKE-SEARCH", Modality = "ct" });

            Check("a modality filter narrows the list, matched without case",
                byType.Items.Count == 1 && byType.Items[0].Modality == "CT",
                byType.Items.Count + " item(s) for ct");

            StudySearchResultDto byPartialPatient = service.SearchStudies(new StudySearchQueryDto { PatientId = "P-SMOKE" });

            Check("filters are exact, not a prefix or LIKE match", byPartialPatient.Items.Count == 0,
                byPartialPatient.Items.Count + " item(s) for a partial code");

            StudySearchResultDto unmatched = service.SearchStudies(new StudySearchQueryDto { AccessionNumber = "RAD-00009003" });

            Check("an unmatched study is listed, with no patient",
                unmatched.Items.Count == 1 && string.IsNullOrEmpty(unmatched.Items[0].PatientId),
                unmatched.Items.Count == 0 ? "(none)" : "PatientId=" + (unmatched.Items[0].PatientId ?? "(null)"));

            StudySearchResultDto oneDay = service.SearchStudies(new StudySearchQueryDto
            {
                FromDate = new DateTime(2026, 3, 2),
                ToDate = new DateTime(2026, 3, 2)
            });

            Check("a one-day window returns that day and nothing either side",
                oneDay.Items.Count == 1 && oneDay.Items[0].AccessionNumber == "RAD-00009002",
                oneDay.Items.Count + " item(s): " + string.Join(",", oneDay.Items.Select(i => i.AccessionNumber)));

            StudySearchResultDto capped = service.SearchStudies(new StudySearchQueryDto { Take = 1 });

            Check("a capped page says it was capped",
                capped.Truncated && capped.Items.Count == 1 && capped.Take == 1,
                "Truncated=" + capped.Truncated + ", count=" + capped.Items.Count);

            StudySearchResultDto exactPage = service.SearchStudies(new StudySearchQueryDto { PatientId = "P-SMOKE-SEARCH", Take = 2 });

            Check("a page that holds every match is not reported as capped",
                !exactPage.Truncated && exactPage.Items.Count == 2,
                "Truncated=" + exactPage.Truncated + ", count=" + exactPage.Items.Count + " of 2 matching");

            Execute(connectionString,
                "UPDATE dbo.CORE_CFG_Parameters SET ParameterValue = '0' WHERE ParameterGroupName = 'Radiology' AND ParameterName = 'Radiology.Integration.StudyIndexRead'");

            bool indexFlagRefused;
            try
            {
                new RadiologyIntegrationService(connectionString, false)
                    .SearchStudies(new StudySearchQueryDto { PatientId = "P-SMOKE-SEARCH" });
                indexFlagRefused = false;
            }
            catch (RadiologyIntegrationDisabledException ex)
            {
                indexFlagRefused = ex.FlagKey == RadiologyFlagKeys.StudyIndexRead;
            }
            finally
            {
                Execute(connectionString,
                    "UPDATE dbo.CORE_CFG_Parameters SET ParameterValue = '1' WHERE ParameterGroupName = 'Radiology' AND ParameterName = 'Radiology.Integration.StudyIndexRead'");
            }

            Check("the study list is refused when the index read flag is off", indexFlagRefused, "flag-off did not refuse");
        }

        /// <summary>
        /// Phase 3, second half: priors beside the study being read, and the legacy link shape.
        /// </summary>
        private static void CheckPriorsAndLegacyLinks(string connectionString, RadiologyIntegrationService service)
        {
            Execute(connectionString,
                "DELETE FROM dbo.RAD_INT_Study WHERE StudyInstanceUID LIKE '9.9.9.12.%';" +
                "INSERT INTO dbo.RAD_INT_Study (StudyInstanceUID, AccessionNumber, PatientId, StudyDate, StudyDateUtc," +
                " Modality, StudyDescription, StorageBackend, IsAvailable, CreatedOn) VALUES" +
                " ('9.9.9.12.1', 'RAD-00009101', 'P-SMOKE-PRIOR', '20260101 08:00:00', '20260101 08:00:00', 'CT', 'CT HEAD', 'PACS', 1, GETUTCDATE())," +
                " ('9.9.9.12.2', 'RAD-00009102', 'P-SMOKE-PRIOR', '20260201 09:00:00', '20260201 09:00:00', 'CT', 'CT HEAD', 'PACS', 1, GETUTCDATE())," +
                " ('9.9.9.12.3', 'RAD-00009103', 'P-SMOKE-PRIOR', '20260301 10:00:00', '20260301 10:00:00', 'MR', 'MR BRAIN', 'PACS', 1, GETUTCDATE())," +
                " ('9.9.9.12.4', 'RAD-00009104', 'P-OTHER',        '20260301 11:00:00', '20260301 11:00:00', 'CT', 'CT ABDOMEN', 'PACS', 1, GETUTCDATE());");

            IList<StudyIndexDto> priors = service.ListPriors("9.9.9.12.3", 10);

            Check("priors list the same patient's earlier studies, excluding the one on screen",
                priors.Count == 2 && priors.All(p => p.StudyInstanceUID != "9.9.9.12.3") && priors.All(p => p.PatientId == "P-SMOKE-PRIOR"),
                priors.Count + " prior(s): " + string.Join(",", priors.Select(p => p.StudyInstanceUID)));

            Check("priors are newest first",
                priors.Count == 2 && priors[0].StudyInstanceUID == "9.9.9.12.2",
                priors.Count == 0 ? "(none)" : priors[0].StudyInstanceUID);

            Check("a prior limit is applied",
                service.ListPriors("9.9.9.12.3", 1).Count == 1,
                service.ListPriors("9.9.9.12.3", 1).Count + " item(s) for take=1");

            Check("priors never cross patients",
                service.ListPriors("9.9.9.12.4", 10).Count == 0,
                service.ListPriors("9.9.9.12.4", 10).Count + " item(s) for a single-study patient");

            Check("an unlinked study has no priors rather than every study",
                service.ListPriors("9.9.9.11.3", 10).Count == 0,
                service.ListPriors("9.9.9.11.3", 10).Count + " item(s) for a study with no patient");

            Check("an unknown study has no priors",
                service.ListPriors("9.9.9.12.99", 10).Count == 0,
                service.ListPriors("9.9.9.12.99", 10).Count + " item(s)");

            // The legacy viewer's URL shape belongs to the hospital, so the only thing worth asserting is that
            // the substitution is faithful and that a link is refused rather than guessed.
            string byStudy = LegacyViewerLink.Build("http://legacy.example/viewer?study={studyInstanceUid}", "1.2.3.4", null);
            Check("a legacy link substitutes the study uid", byStudy == "http://legacy.example/viewer?study=1.2.3.4", byStudy ?? "(null)");

            string byAccession = LegacyViewerLink.Build("http://legacy.example/viewer?acc={accession}", null, "RAD-00000003");
            Check("a legacy link substitutes the accession", byAccession == "http://legacy.example/viewer?acc=RAD-00000003", byAccession ?? "(null)");

            string escaped = LegacyViewerLink.Build("http://legacy.example/v?a={accession}", null, "RAD 1/2");
            Check("a legacy link escapes the value it inserts", escaped == "http://legacy.example/v?a=RAD%201%2F2", escaped ?? "(null)");

            Check("no template means no legacy link", LegacyViewerLink.Build(null, "1.2.3", "RAD-1") == null, "null expected");

            Check("a template without a placeholder is refused",
                LegacyViewerLink.Build("http://legacy.example/viewer", "1.2.3", "RAD-1") == null, "null expected");

            Check("a non-http legacy template is refused",
                LegacyViewerLink.Build("javascript:alert(1){studyInstanceUid}", "1.2.3", null) == null, "null expected");

            Check("a template with an unfilled placeholder is refused",
                LegacyViewerLink.Build("http://legacy.example/v?study={studyInstanceUid}", null, null) == null, "null expected");
        }

        private static void Execute(string connectionString, string sql)
        {
            using (SqlConnection connection = new SqlConnection(connectionString))
            {
                connection.Open();
                using (SqlCommand command = connection.CreateCommand())
                {
                    command.CommandText = sql;
                    command.CommandTimeout = 60;
                    command.ExecuteNonQuery();
                }
            }
        }

        private static void Check(string name, bool passed, string detail = null)
        {
            _checks++;

            if (passed)
            {
                Console.WriteLine("PASS  " + name);
                return;
            }

            _failures++;
            Console.WriteLine("FAIL  " + name + (string.IsNullOrEmpty(detail) ? string.Empty : "  [" + detail + "]"));
        }

        private static string RedactConnectionString(string connectionString)
        {
            try
            {
                SqlConnectionStringBuilder builder = new SqlConnectionStringBuilder(connectionString);
                builder.Password = string.Empty;
                builder.UserID = string.IsNullOrEmpty(builder.UserID) ? string.Empty : "***";
                return builder.ConnectionString;
            }
            catch (Exception)
            {
                return "(unparseable connection string)";
            }
        }
    }
}
