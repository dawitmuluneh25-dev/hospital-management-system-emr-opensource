using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Data.SqlClient;
using System.Globalization;
using System.Linq;
using DanpheEMR.Contracts.Radiology;
using DanpheEMR.RadiologyIntegration.Entities;
using Newtonsoft.Json;

namespace DanpheEMR.RadiologyIntegration
{
    /// <summary>
    /// Phase 1 implementation of the integration domain over <c>RAD_INT_*</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Deliberate choices worth knowing before extending it:
    /// </para>
    /// <list type="bullet">
    /// <item><description>
    /// No reimplementation of order or report logic. The index records what the gateway saw; the
    /// EMR keeps owning clinical state. That is why nothing here writes a <c>RAD_*</c> table.
    /// </description></item>
    /// <item><description>
    /// Unmatched is a first-class outcome, not an error: the study row is written with a null
    /// patient and an entry is queued for a human. There is no fuzzy matching anywhere — a
    /// wrong-patient link is worse than an unmatched study.
    /// </description></item>
    /// <item><description>
    /// Registration is idempotent on <c>StudyInstanceUID</c>, so an at-least-once gateway can
    /// replay a message safely.
    /// </description></item>
    /// </list>
    /// </remarks>
    public class RadiologyIntegrationService : IRadiologyIntegrationService
    {
        // Interface-log vocabulary. Kept as constants because these values are matched by the dedupe
        // query above: a typo turns a duplicate into a second row rather than an error.
        private const string MessageDirectionInbound = "IN";
        private const string MessageProtocolHl7 = "HL7v2";
        private const string MessageStatusReceived = "RECEIVED";
        private const string MessageStatusFailed = "FAILED";

        // Outbox vocabulary. The verdicts are the gateway's report of what the peer did; the states
        // are what the row stores afterwards. They are deliberately not the same set: RETRY stores
        // as PENDING, because "retry" is an instruction and "pending" is a state.
        private const string PayloadTypeOruR01 = "ORU_R01";
        private const int MaxReportTextLength = 200000;

        // Worklist bounds. The window and the row cap exist because a C-FIND is an unauthenticated
        // read against the clinical database: a scanner repeating a month-wide query every ten
        // seconds must not be able to turn that into a full table scan.
        private const int DefaultWorklistLookAheadDays = 1;
        private const int MaxWorklistWindowDays = 31;
        private const int DefaultWorklistTake = 100;
        private const int MaxWorklistTake = 500;
        private const int MaxWorklistScanRows = 2000;

        // Priors: the list beside the study being read. Ten is more than a comparison usually needs and
        // few enough that the page stays a page.
        private const int DefaultPriorsTake = 10;
        private const int MaxPriorsTake = 20;
        private const string DefaultDestination = "RIS";
        private const string VerdictSent = "SENT";
        private const string VerdictRetry = "RETRY";
        private const string VerdictDeadLetter = "DEAD_LETTER";

        private readonly string _connectionString;
        private readonly bool _auditEnabled;

        // Cached per service instance (scoped per request), so a single request reads the flag
        // table at most once.
        private Dictionary<string, bool> _flagCache;

        /// <summary>Creates the service over an EMR connection string.</summary>
        /// <param name="connectionString">EMR database connection string.</param>
        /// <param name="auditEnabled">Value of <c>IsAuditEnable</c>; controls audit custom fields.</param>
        public RadiologyIntegrationService(string connectionString, bool auditEnabled)
        {
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new ArgumentNullException(nameof(connectionString));
            }

            _connectionString = connectionString;
            _auditEnabled = auditEnabled;
        }

        /// <inheritdoc />
        public bool IsEnabled(string flagKey)
        {
            if (string.IsNullOrWhiteSpace(flagKey))
            {
                return false;
            }

            using (RadiologyIntegrationDbContext db = NewContext())
            {
                return ReadFlags(db).TryGetValue(flagKey, out bool value) && value;
            }
        }

        /// <inheritdoc />
        public StudyRegistrationResultDto RegisterStudy(StudyRegistrationDto study, RadiologyActor actor)
        {
            if (study == null)
            {
                throw new RadiologyIntegrationValidationException("A study payload is required.");
            }

            string studyUid = (study.StudyInstanceUID ?? string.Empty).Trim();
            if (!RadiologyConstants.IsPlausibleStudyInstanceUid(studyUid))
            {
                throw new RadiologyIntegrationValidationException(
                    "StudyInstanceUID is missing or is not a valid DICOM UID (digits and dots, max 64 characters).");
            }

            actor = actor ?? RadiologyActor.Service(null);

            using (RadiologyIntegrationDbContext db = NewContext())
            {
                using (DbContextTransaction tx = db.Database.BeginTransaction())
                {
                    try
                    {
                        EnsureEnabled(db, RadiologyFlagKeys.StudyRegistration);
                        ApplyAuditActor(db, actor);

                        StudyRegistrationResultDto result = UpsertStudy(db, study, studyUid, actor);
                        tx.Commit();
                        return result;
                    }
                    catch
                    {
                        tx.Rollback();
                        throw;
                    }
                }
            }
        }

        /// <inheritdoc />
        public StudyIndexDto GetStudy(string studyInstanceUid)
        {
            string studyUid = (studyInstanceUid ?? string.Empty).Trim();
            if (studyUid.Length == 0)
            {
                return null;
            }

            using (RadiologyIntegrationDbContext db = NewContext())
            {
                EnsureEnabled(db, RadiologyFlagKeys.StudyIndexRead);

                RadiologyIntegrationStudy row = db.Studies
                    .AsNoTracking()
                    .FirstOrDefault(s => s.StudyInstanceUID == studyUid);

                return row == null ? null : ToStudyIndexDto(row);
            }
        }

        /// <inheritdoc />
        public IList<StudyIndexDto> ListStudies(long afterStudyIndexId, int take)
        {
            long cursor = afterStudyIndexId < 0 ? 0 : afterStudyIndexId;
            int pageSize = take < 1 ? 200 : (take > 500 ? 500 : take);

            using (RadiologyIntegrationDbContext db = NewContext())
            {
                EnsureEnabled(db, RadiologyFlagKeys.StudyIndexRead);

                return db.Studies
                    .AsNoTracking()
                    .Where(s => (long)s.StudyIndexId > cursor)
                    .OrderBy(s => s.StudyIndexId)
                    .Take(pageSize)
                    .ToList()
                    .Select(ToStudyIndexDto)
                    .ToList();
            }
        }

        /// <inheritdoc />
        public StudySearchResultDto SearchStudies(StudySearchQueryDto query)
        {
            query = query ?? new StudySearchQueryDto();

            // Clamped here rather than at the controller: the endpoint and the screen must not be able
            // to disagree about how many rows "all of them" is.
            int take = query.Take < 1
                ? StudySearchLimits.DefaultTake
                : (query.Take > StudySearchLimits.MaxTake ? StudySearchLimits.MaxTake : query.Take);

            string patientId = (query.PatientId ?? string.Empty).Trim();
            string accession = (query.AccessionNumber ?? string.Empty).Trim();
            string modality = (query.Modality ?? string.Empty).Trim().ToUpperInvariant();

            using (RadiologyIntegrationDbContext db = NewContext())
            {
                EnsureEnabled(db, RadiologyFlagKeys.StudyIndexRead);

                IQueryable<RadiologyIntegrationStudy> rows = db.Studies.AsNoTracking();

                if (patientId.Length > 0)
                {
                    rows = rows.Where(s => s.PatientId == patientId);
                }

                if (accession.Length > 0)
                {
                    rows = rows.Where(s => s.AccessionNumber == accession);
                }

                if (modality.Length > 0)
                {
                    rows = rows.Where(s => s.Modality == modality);
                }

                if (query.FromDate.HasValue)
                {
                    DateTime from = query.FromDate.Value.Date;
                    rows = rows.Where(s => s.StudyDate >= from);
                }

                if (query.ToDate.HasValue)
                {
                    // Half-open upper bound: a study stamped 23:59:59 on the last day belongs to the
                    // window, one stamped 00:00:00 the next day does not.
                    DateTime toExclusive = query.ToDate.Value.Date.AddDays(1);
                    rows = rows.Where(s => s.StudyDate < toExclusive);
                }

                // One extra row is read purely to answer "was there more?" without a second COUNT over
                // a clinical table. Newest first, with the key as the tiebreak so paging is stable when
                // several studies share a date.
                List<RadiologyIntegrationStudy> page = rows
                    .OrderByDescending(s => s.StudyDate)
                    .ThenByDescending(s => s.StudyIndexId)
                    .Take(take + 1)
                    .ToList();

                bool truncated = page.Count > take;
                if (truncated)
                {
                    page.RemoveAt(page.Count - 1);
                }

                return new StudySearchResultDto
                {
                    Items = page.Select(ToStudyIndexDto).ToList(),
                    Truncated = truncated,
                    Take = take
                };
            }
        }

        /// <inheritdoc />
        public IList<StudyIndexDto> ListPriors(string studyInstanceUid, int take)
        {
            string studyUid = (studyInstanceUid ?? string.Empty).Trim();
            if (studyUid.Length == 0)
            {
                return new List<StudyIndexDto>();
            }

            int pageSize = take < 1 ? DefaultPriorsTake : (take > MaxPriorsTake ? MaxPriorsTake : take);

            using (RadiologyIntegrationDbContext db = NewContext())
            {
                EnsureEnabled(db, RadiologyFlagKeys.StudyIndexRead);

                RadiologyIntegrationStudy current = db.Studies
                    .AsNoTracking()
                    .FirstOrDefault(s => s.StudyInstanceUID == studyUid);

                // An unindexed study, or one nobody has linked to a patient yet, has no defensible prior
                // set. Returning the whole index for an empty patient id would be the worst answer
                // available, so that case is empty rather than "everything".
                if (current == null || string.IsNullOrWhiteSpace(current.PatientId))
                {
                    return new List<StudyIndexDto>();
                }

                string patientId = current.PatientId;

                return db.Studies
                    .AsNoTracking()
                    .Where(s => s.PatientId == patientId && s.StudyInstanceUID != studyUid)
                    .OrderByDescending(s => s.StudyDate)
                    .ThenByDescending(s => s.StudyIndexId)
                    .Take(pageSize)
                    .ToList()
                    .Select(ToStudyIndexDto)
                    .ToList();
            }
        }

        /// <inheritdoc />
        public ViewerTokenDto IssueViewerToken(
            string studyInstanceUid,
            int userId,
            string issuerIp,
            int ttlMinutes,
            string signingKey)
        {
            if (string.IsNullOrWhiteSpace(studyInstanceUid))
            {
                throw new ArgumentException("A study instance UID is required.", nameof(studyInstanceUid));
            }

            if (userId <= 0)
            {
                throw new ArgumentException("A user is required to issue a viewer token.", nameof(userId));
            }

            using (RadiologyIntegrationDbContext db = NewContext())
            {
                EnsureEnabled(db, RadiologyFlagKeys.ViewerToken);

                // Only indexed studies get tokens. Issuing one for an unknown UID would create a
                // credential for a study the EMR cannot vouch for.
                RadiologyIntegrationStudy study = db.Studies
                    .AsNoTracking()
                    .FirstOrDefault(s => s.StudyInstanceUID == studyInstanceUid);

                if (study == null)
                {
                    throw new InvalidOperationException(
                        "Study '" + studyInstanceUid + "' is not in the index, so no viewer token can be issued.");
                }

                DateTime now = DateTime.UtcNow;
                Guid jti = Guid.NewGuid();
                int minutes = ViewerAccessTokenCodec.ClampLifetime(ttlMinutes);

                string token = ViewerAccessTokenCodec.Create(jti, userId, studyInstanceUid, now, minutes, signingKey);

                db.ViewerTokens.Add(new RadiologyIntegrationViewerToken
                {
                    Jti = jti,
                    UserId = userId,
                    StudyInstanceUID = studyInstanceUid,
                    IssuedOn = now,
                    ExpiresOn = now.AddMinutes(minutes),
                    ConsumedOn = null,
                    IssuerIp = Trim(issuerIp, 45),
                    CreatedBy = userId,
                    CreatedOn = now
                });

                db.SaveChanges();

                return new ViewerTokenDto
                {
                    Token = token,
                    Jti = jti,
                    StudyInstanceUID = studyInstanceUid,
                    IssuedOn = now,
                    ExpiresOn = now.AddMinutes(minutes)
                };
            }
        }

        /// <inheritdoc />
        public ViewerTokenRedemptionDto RedeemViewerToken(
            string token,
            string studyInstanceUid,
            string signingKey,
            DateTime nowUtc)
        {
            ViewerAccessTokenResult verification =
                ViewerAccessTokenCodec.Verify(token, signingKey, studyInstanceUid, nowUtc);

            if (!verification.IsValid)
            {
                return Rejected(verification.Failure);
            }

            using (RadiologyIntegrationDbContext db = NewContext())
            {
                EnsureEnabled(db, RadiologyFlagKeys.ViewerToken);

                // Single use is enforced by the update, not by a read-then-write: two concurrent
                // requests for the same grant must not both succeed, and only the database can
                // arbitrate that.
                int affected = db.Database.ExecuteSqlCommand(
                    "UPDATE RAD_INT_ViewerToken SET ConsumedOn = @p0 " +
                    "WHERE Jti = @p1 AND ConsumedOn IS NULL AND ExpiresOn >= @p0",
                    nowUtc,
                    verification.Jti);

                if (affected == 0)
                {
                    RadiologyIntegrationViewerToken existing = db.ViewerTokens
                        .AsNoTracking()
                        .FirstOrDefault(t => t.Jti == verification.Jti);

                    return Rejected(existing == null
                        ? "The token is not on record."
                        : existing.ConsumedOn.HasValue
                            ? "The token has already been used."
                            : "The token has expired.");
                }

                return new ViewerTokenRedemptionDto
                {
                    Accepted = true,
                    StudyInstanceUID = verification.StudyInstanceUid,
                    UserId = verification.UserId,
                    Jti = verification.Jti
                };
            }
        }

        private static ViewerTokenRedemptionDto Rejected(string reason)
        {
            return new ViewerTokenRedemptionDto { Accepted = false, Reason = reason };
        }

        /// <inheritdoc />
        public IList<UnmatchedStudyDto> GetUnmatched(int take)
        {
            int pageSize = take < 1 ? 50 : (take > 200 ? 200 : take);

            using (RadiologyIntegrationDbContext db = NewContext())
            {
                EnsureEnabled(db, RadiologyFlagKeys.UnmatchedQueue);

                return db.UnmatchedStudies
                    .AsNoTracking()
                    .Where(u => u.ResolvedStudyIndexId == null)
                    .OrderBy(u => u.ReceivedOn)
                    .Take(pageSize)
                    .ToList()
                    .Select(ToUnmatchedDto)
                    .ToList();
            }
        }

        /// <inheritdoc />
        public StudyRegistrationResultDto LinkUnmatched(int unmatchedId, UnmatchedLinkRequestDto request, RadiologyActor actor)
        {
            if (request == null)
            {
                throw new RadiologyIntegrationValidationException("A link request is required.");
            }

            string patientId = (request.PatientId ?? string.Empty).Trim();
            if (patientId.Length == 0)
            {
                throw new RadiologyIntegrationValidationException("PatientId is required to link an unmatched study.");
            }

            string reason = (request.Reason ?? string.Empty).Trim();
            if (reason.Length < 4)
            {
                // Break-glass style control: a link without a reason is not reviewable.
                throw new RadiologyIntegrationValidationException(
                    "A reason of at least 4 characters is required to link an unmatched study.");
            }

            actor = actor ?? RadiologyActor.System();

            using (RadiologyIntegrationDbContext db = NewContext())
            {
                using (DbContextTransaction tx = db.Database.BeginTransaction())
                {
                    try
                    {
                        EnsureEnabled(db, RadiologyFlagKeys.UnmatchedQueue);
                        ApplyAuditActor(db, actor);

                        RadiologyIntegrationUnmatchedStudy unmatched = db.UnmatchedStudies
                            .FirstOrDefault(u => u.UnmatchedId == unmatchedId && u.ResolvedStudyIndexId == null);

                        if (unmatched == null)
                        {
                            throw new RadiologyIntegrationValidationException(
                                "Unmatched study " + unmatchedId + " does not exist or is already resolved.");
                        }

                        RadiologyIntegrationStudy study = db.Studies
                            .FirstOrDefault(s => s.StudyInstanceUID == unmatched.StudyInstanceUID);

                        if (study == null)
                        {
                            throw new RadiologyIntegrationValidationException(
                                "Index row for study " + unmatched.StudyInstanceUID + " is missing; register it before linking.");
                        }

                        DateTime now = DateTime.UtcNow;
                        study.PatientId = patientId;
                        study.PatientVisitId = request.PatientVisitId ?? study.PatientVisitId;
                        study.ImagingRequisitionId = request.ImagingRequisitionId ?? study.ImagingRequisitionId;
                        study.ModifiedBy = actor.Id;
                        study.ModifiedOn = now;

                        db.StudyLinks.Add(new RadiologyIntegrationStudyLink
                        {
                            StudyIndexId = study.StudyIndexId,
                            ImagingRequisitionId = study.ImagingRequisitionId,
                            LinkSource = RadiologyConstants.LinkSourceManual,
                            CreatedBy = actor.Id,
                            CreatedOn = now
                        });

                        unmatched.ResolvedStudyIndexId = study.StudyIndexId;
                        unmatched.ModifiedBy = actor.Id;
                        unmatched.ModifiedOn = now;

                        AddWorkflowEvent(db, study.ImagingRequisitionId, "STUDY_LINKED", actor, now,
                            "Manual link from unmatched id " + unmatchedId + ": " + reason);

                        db.SaveChanges();

                        tx.Commit();

                        return new StudyRegistrationResultDto
                        {
                            StudyIndexId = study.StudyIndexId,
                            StudyInstanceUID = study.StudyInstanceUID,
                            Created = false,
                            Matched = true,
                            LinkSource = RadiologyConstants.LinkSourceManual,
                            Message = "Unmatched study linked to patient " + patientId + "."
                        };
                    }
                    catch
                    {
                        tx.Rollback();
                        throw;
                    }
                }
            }
        }

        /// <inheritdoc />
        public WorkflowStateDto GetWorkflowState(int imagingRequisitionId)
        {
            using (RadiologyIntegrationDbContext db = NewContext())
            {
                EnsureEnabled(db, RadiologyFlagKeys.WorkflowState);

                List<RadiologyIntegrationWorkflowEvent> events = db.WorkflowEvents
                    .AsNoTracking()
                    .Where(e => e.ImagingRequisitionId == imagingRequisitionId)
                    .OrderBy(e => e.OccurredOn)
                    .ThenBy(e => e.EventId)
                    .ToList();

                WorkflowStateDto state = new WorkflowStateDto
                {
                    ImagingRequisitionId = imagingRequisitionId,
                    CurrentState = events.Count == 0 ? "UNKNOWN" : events[events.Count - 1].ToState
                };

                state.Events.AddRange(events.Select(e => new WorkflowEventDto
                {
                    EventId = e.EventId,
                    FromState = e.FromState,
                    ToState = e.ToState,
                    Actor = e.Actor,
                    ActorType = e.ActorType,
                    OccurredOn = e.OccurredOn,
                    Detail = e.Detail
                }));

                return state;
            }
        }

        /// <inheritdoc />
        public AdtResultDto RecordAdt(AdtMessageDto message, RadiologyActor actor)
        {
            if (message == null)
            {
                throw new RadiologyIntegrationValidationException("An ADT message is required.");
            }

            string controlId = (message.ControlId ?? string.Empty).Trim();
            if (controlId.Length == 0)
            {
                throw new RadiologyIntegrationValidationException("ControlId (MSH-10) is required.");
            }

            string messageType = (message.MessageType ?? string.Empty).Trim();
            if (messageType.Length == 0)
            {
                throw new RadiologyIntegrationValidationException("MessageType (MSH-9) is required.");
            }

            actor = actor ?? RadiologyActor.System();

            using (RadiologyIntegrationDbContext db = NewContext())
            {
                EnsureEnabled(db, RadiologyFlagKeys.AdtUpdates);

                // Idempotent on the control id: a retransmission after a timeout is the same message.
                RadiologyIntegrationMessageLog existing = db.MessageLog
                    .FirstOrDefault(m => m.Protocol == MessageProtocolHl7 && m.ControlId == controlId);

                if (existing != null)
                {
                    return new AdtResultDto
                    {
                        Accepted = existing.Status != MessageStatusFailed,
                        Duplicate = true,
                        MessageLogId = existing.MessageLogId,
                        Status = existing.Status,
                        Message = "Control id " + controlId + " was already recorded (" + existing.Status +
                                  "); nothing new was written."
                    };
                }

                DateTime now = DateTime.UtcNow;

                RadiologyIntegrationMessageLog row = new RadiologyIntegrationMessageLog
                {
                    Direction = MessageDirectionInbound,
                    Protocol = MessageProtocolHl7,
                    MessageType = messageType,
                    ControlId = controlId,
                    PayloadRef = Trim(message.PayloadRef, 512),
                    Status = MessageStatusReceived,
                    AttemptCount = 0,
                    FirstSeenOn = now,
                    LastAttemptOn = now,
                    CreatedBy = actor.Id,
                    CreatedOn = now
                };

                db.MessageLog.Add(row);
                db.SaveChanges();

                return new AdtResultDto
                {
                    Accepted = true,
                    Duplicate = false,
                    MessageLogId = row.MessageLogId,
                    Status = row.Status,
                    // Stating the limit in the response, not only in the log: a caller that assumes
                    // demographics were applied would be wrong about a patient's record.
                    Message = "Recorded " + messageType + " (control id " + controlId + "). " +
                              "Patient demographics were not changed: no decision on demographic authority is signed."
                };
            }
        }

        /// <inheritdoc />
        public OutboxEnqueueResultDto EnqueueResult(ResultDeliveryDto result, string destination, RadiologyActor actor)
        {
            if (result == null)
            {
                throw new RadiologyIntegrationValidationException("A result payload is required.");
            }

            string studyUid = (result.StudyInstanceUID ?? string.Empty).Trim();
            if (!RadiologyConstants.IsPlausibleStudyInstanceUid(studyUid))
            {
                throw new RadiologyIntegrationValidationException(
                    "StudyInstanceUID is missing or is not a valid DICOM UID (digits and dots, max 64 characters).");
            }

            string accession = (result.AccessionNumber ?? string.Empty).Trim();
            if (accession.Length == 0)
            {
                // Without an accession the RIS cannot tie the result to its order, so the message
                // would be delivered and then discarded at the far end - worse than refusing it here.
                throw new RadiologyIntegrationValidationException(
                    "AccessionNumber is required: it is the join key with the order.");
            }

            string status = NormaliseReportStatus(result.ReportStatus);
            if (status == null)
            {
                throw new RadiologyIntegrationValidationException(
                    "ReportStatus must be F (final), P (preliminary) or C (corrected); found '" +
                    (result.ReportStatus ?? "null") + "'.");
            }

            // Stored normalised so the same report version always produces the same key.
            result.ReportStatus = status;

            string destinationName = string.IsNullOrWhiteSpace(destination)
                ? DefaultDestination
                : destination.Trim();

            string key = BuildResultIdempotencyKey(accession, studyUid, status, result.SignedOn);

            actor = actor ?? RadiologyActor.System();

            using (RadiologyIntegrationDbContext db = NewContext())
            {
                using (DbContextTransaction tx = db.Database.BeginTransaction())
                {
                    try
                    {
                        EnsureEnabled(db, RadiologyFlagKeys.ResultDelivery);

                        RadiologyIntegrationOutbox existing = db.Outbox
                            .FirstOrDefault(o => o.IdempotencyKey == key);

                        if (existing != null)
                        {
                            tx.Commit();

                            return new OutboxEnqueueResultDto
                            {
                                OutboxId = existing.OutboxId,
                                Duplicate = true,
                                State = existing.State,
                                Message = "A row for this report version is already queued (" + existing.State +
                                          "); nothing new was written. Key: " + key
                            };
                        }

                        DateTime now = DateTime.UtcNow;

                        RadiologyIntegrationOutbox row = new RadiologyIntegrationOutbox
                        {
                            Destination = Trim(destinationName, 128),
                            PayloadType = PayloadTypeOruR01,
                            // The queue's own working copy. It holds report text and demographics but
                            // never pixels, and it is the row's payload rather than a copy of a
                            // received message - the "reference, never the body" rule in §9.3 is
                            // about logging traffic, not about the work a queue is carrying.
                            PayloadJson = JsonConvert.SerializeObject(result),
                            IdempotencyKey = key,
                            NextAttemptOn = now,
                            AttemptCount = 0,
                            State = RadiologyConstants.OutboxStatePending,
                            CreatedBy = actor.Id,
                            CreatedOn = now
                        };

                        ApplyAuditActor(db, actor);

                        db.Outbox.Add(row);
                        db.SaveChanges();

                        tx.Commit();

                        return new OutboxEnqueueResultDto
                        {
                            OutboxId = row.OutboxId,
                            Duplicate = false,
                            State = row.State,
                            Message = "Queued " + PayloadTypeOruR01 + " for " + row.Destination +
                                      " (status " + status + "). Key: " + key
                        };
                    }
                    catch
                    {
                        tx.Rollback();
                        throw;
                    }
                }
            }
        }

        /// <inheritdoc />
        public IList<OutboxItemDto> ListOutbox(int take, DateTime nowUtc)
        {
            int pageSize = take < 1 ? 20 : (take > 100 ? 100 : take);

            using (RadiologyIntegrationDbContext db = NewContext())
            {
                EnsureEnabled(db, RadiologyFlagKeys.ResultDelivery);

                // SENDING is claimable on purpose. There is no exclusive claim here, so a row left
                // mid-flight by a process that was killed would otherwise sit unresolved forever;
                // a duplicate attempt is the cheaper failure, and the receiver dedupes on the key.
                return db.Outbox
                    .AsNoTracking()
                    .Where(o => (o.State == RadiologyConstants.OutboxStatePending
                                 || o.State == RadiologyConstants.OutboxStateSending)
                                && o.NextAttemptOn <= nowUtc)
                    .OrderBy(o => o.NextAttemptOn)
                    .ThenBy(o => o.OutboxId)
                    .Take(pageSize)
                    .ToList()
                    .Select(ToOutboxItemDto)
                    .ToList();
            }
        }

        /// <inheritdoc />
        public OutboxOutcomeResultDto ReportOutboxOutcome(OutboxOutcomeDto outcome, RadiologyActor actor)
        {
            if (outcome == null)
            {
                throw new RadiologyIntegrationValidationException("An outcome is required.");
            }

            if (outcome.OutboxId <= 0)
            {
                throw new RadiologyIntegrationValidationException("OutboxId must be a positive row id.");
            }

            string verdict = (outcome.State ?? string.Empty).Trim().ToUpperInvariant();
            if (verdict != VerdictSent && verdict != VerdictRetry && verdict != VerdictDeadLetter)
            {
                throw new RadiologyIntegrationValidationException(
                    "State must be SENT, RETRY or DEAD_LETTER; found '" + (outcome.State ?? "null") + "'.");
            }

            actor = actor ?? RadiologyActor.System();

            using (RadiologyIntegrationDbContext db = NewContext())
            {
                using (DbContextTransaction tx = db.Database.BeginTransaction())
                {
                    try
                    {
                        EnsureEnabled(db, RadiologyFlagKeys.ResultDelivery);

                        RadiologyIntegrationOutbox row = db.Outbox
                            .FirstOrDefault(o => o.OutboxId == outcome.OutboxId);

                        if (row == null)
                        {
                            throw new RadiologyIntegrationValidationException(
                                "Outbox row " + outcome.OutboxId + " does not exist.");
                        }

                        // Delivered is terminal. A duplicate or late report must not resurrect the
                        // row and send a final result a second time.
                        if (row.State == RadiologyConstants.OutboxStateSent)
                        {
                            tx.Commit();

                            return new OutboxOutcomeResultDto
                            {
                                OutboxId = row.OutboxId,
                                State = row.State,
                                AttemptCount = row.AttemptCount,
                                NextAttemptOn = null,
                                Message = "Row " + row.OutboxId +
                                          " is already SENT; the reported outcome was ignored."
                            };
                        }

                        DateTime now = DateTime.UtcNow;

                        row.AttemptCount = row.AttemptCount + 1;
                        row.ModifiedBy = actor.Id;
                        row.ModifiedOn = now;

                        if (verdict == VerdictSent)
                        {
                            row.State = RadiologyConstants.OutboxStateSent;
                            row.LastError = null;
                        }
                        else if (verdict == VerdictRetry)
                        {
                            row.State = RadiologyConstants.OutboxStatePending;
                            row.LastError = Trim(DescribeFailure(outcome), 1024);
                            row.NextAttemptOn = NextAttemptAfter(now, row.AttemptCount);
                        }
                        else
                        {
                            row.State = RadiologyConstants.OutboxStateDeadLettered;
                            row.LastError = Trim(DescribeFailure(outcome), 1024);
                            row.NextAttemptOn = now;
                        }

                        db.SaveChanges();
                        tx.Commit();

                        bool terminal = row.State == RadiologyConstants.OutboxStateSent
                                        || row.State == RadiologyConstants.OutboxStateDeadLettered;

                        return new OutboxOutcomeResultDto
                        {
                            OutboxId = row.OutboxId,
                            State = row.State,
                            AttemptCount = row.AttemptCount,
                            NextAttemptOn = terminal ? (DateTime?)null : row.NextAttemptOn,
                            Message = verdict == VerdictSent
                                ? "Row " + row.OutboxId + " marked SENT after " + row.AttemptCount + " attempt(s)."
                                : verdict == VerdictRetry
                                    ? "Row " + row.OutboxId + " left PENDING; next attempt at " +
                                      row.NextAttemptOn.ToString("u", CultureInfo.InvariantCulture) + "."
                                    : "Row " + row.OutboxId + " dead-lettered after " + row.AttemptCount +
                                      " attempt(s); it needs an operator."
                        };
                    }
                    catch
                    {
                        tx.Rollback();
                        throw;
                    }
                }
            }
        }

        /// <inheritdoc />
        public OutboxOutcomeResultDto RequeueOutbox(long outboxId, RadiologyActor actor)
        {
            if (outboxId <= 0)
            {
                throw new RadiologyIntegrationValidationException("OutboxId must be a positive row id.");
            }

            actor = actor ?? RadiologyActor.System();

            using (RadiologyIntegrationDbContext db = NewContext())
            {
                using (DbContextTransaction tx = db.Database.BeginTransaction())
                {
                    try
                    {
                        EnsureEnabled(db, RadiologyFlagKeys.ResultDelivery);

                        RadiologyIntegrationOutbox row = db.Outbox
                            .FirstOrDefault(o => o.OutboxId == outboxId);

                        if (row == null)
                        {
                            throw new RadiologyIntegrationValidationException(
                                "Outbox row " + outboxId + " does not exist.");
                        }

                        if (row.State != RadiologyConstants.OutboxStateDeadLettered)
                        {
                            // SENT is terminal (resending a final result is a clinical event), and a
                            // PENDING row is already queued - replaying it would only duplicate work.
                            throw new RadiologyIntegrationValidationException(
                                "Row " + outboxId + " is " + row.State +
                                "; only a DEAD_LETTER row can be replayed.");
                        }

                        DateTime now = DateTime.UtcNow;

                        row.State = RadiologyConstants.OutboxStatePending;
                        row.AttemptCount = 0;
                        row.LastError = null;
                        row.NextAttemptOn = now;
                        row.ModifiedBy = actor.Id;
                        row.ModifiedOn = now;

                        db.SaveChanges();
                        tx.Commit();

                        return new OutboxOutcomeResultDto
                        {
                            OutboxId = row.OutboxId,
                            State = row.State,
                            AttemptCount = row.AttemptCount,
                            NextAttemptOn = row.NextAttemptOn,
                            Message = "Row " + row.OutboxId + " replayed by " + actor.Name + "."
                        };
                    }
                    catch
                    {
                        tx.Rollback();
                        throw;
                    }
                }
            }
        }

        /// <inheritdoc />
        public ReportIntakeResultDto RecordReport(ReportIntakeDto report, RadiologyActor actor)
        {
            if (report == null)
            {
                throw new RadiologyIntegrationValidationException("A report payload is required.");
            }

            string controlId = (report.SourceControlId ?? string.Empty).Trim();
            if (controlId.Length == 0)
            {
                throw new RadiologyIntegrationValidationException(
                    "SourceControlId is required: it is what makes a retried result idempotent rather than a new revision.");
            }

            if (controlId.Length > 200)
            {
                throw new RadiologyIntegrationValidationException("SourceControlId must be at most 200 characters.");
            }

            string status = NormaliseReportStatus(report.ReportStatus);
            if (status == null)
            {
                throw new RadiologyIntegrationValidationException(
                    "ReportStatus must be F, P or C (found '" + (report.ReportStatus ?? "null") + "').");
            }

            string text = (report.ReportText ?? string.Empty).Trim();
            if (text.Length == 0)
            {
                throw new RadiologyIntegrationValidationException(
                    "ReportText is empty: a result with no body is not a result, and storing it would show an empty signed report.");
            }

            if (text.Length > MaxReportTextLength)
            {
                throw new RadiologyIntegrationValidationException(
                    "ReportText exceeds " + MaxReportTextLength + " characters.");
            }

            actor = actor ?? RadiologyActor.System();

            using (RadiologyIntegrationDbContext db = NewContext())
            {
                using (DbContextTransaction tx = db.Database.BeginTransaction())
                {
                    try
                    {
                        EnsureEnabled(db, RadiologyFlagKeys.ReportIntake);
                        ApplyAuditActor(db, actor);

                        RadiologyInboundReport existing = db.InboundReports
                            .FirstOrDefault(r => r.SourceControlId == controlId);

                        if (existing != null)
                        {
                            tx.Commit();
                            return new ReportIntakeResultDto
                            {
                                InboundReportId = existing.InboundReportId,
                                ImagingRequisitionId = existing.ImagingRequisitionId,
                                RevisionNumber = existing.RevisionNumber,
                                Duplicate = true,
                                Status = existing.ReportStatus,
                                Message = "Control id was already recorded as revision "
                                    + existing.RevisionNumber + "; nothing was written."
                            };
                        }

                        int requisitionId = ResolveRequisitionForReport(db, report.AccessionNumber);

                        int previous = db.InboundReports
                            .Where(r => r.ImagingRequisitionId == requisitionId)
                            .Select(r => (int?)r.RevisionNumber)
                            .Max() ?? 0;

                        DateTime now = DateTime.UtcNow;

                        RadiologyInboundReport row = new RadiologyInboundReport
                        {
                            ImagingRequisitionId = requisitionId,
                            AccessionNumber = Trim(report.AccessionNumber, 64),
                            StudyInstanceUID = Trim(report.StudyInstanceUID, 64),
                            ReportStatus = status,
                            ReportText = text,
                            SignedOn = NormaliseToUtc(report.SignedOn),
                            SourceControlId = controlId,
                            SourceApplication = Trim(report.SourceApplication, 180),
                            SourceFacility = Trim(report.SourceFacility, 180),
                            RevisionNumber = previous + 1,
                            ReceivedOn = now,
                            CreatedBy = actor.Id > 0 ? actor.Id : (int?)null
                        };

                        db.InboundReports.Add(row);
                        db.SaveChanges();

                        // Projected in the same transaction as the revision, so the two cannot disagree:
                        // a stored revision always has its legacy row, and a legacy row always has one.
                        string projection = ProjectToLegacyReport(db, requisitionId, text, actor.Id);

                        tx.Commit();

                        return new ReportIntakeResultDto
                        {
                            InboundReportId = row.InboundReportId,
                            ImagingRequisitionId = requisitionId,
                            RevisionNumber = row.RevisionNumber,
                            Duplicate = false,
                            Status = row.ReportStatus,
                            Message = "Revision " + row.RevisionNumber + " recorded against requisition "
                                + requisitionId + "; " + projection + "."
                        };
                    }
                    catch
                    {
                        tx.Rollback();
                        throw;
                    }
                }
            }
        }

        /// <inheritdoc />
        public DeadLetterDto RecordDeadLetter(DeadLetterDto deadLetter, RadiologyActor actor)
        {
            if (deadLetter == null)
            {
                throw new RadiologyIntegrationValidationException("A dead-letter entry is required.");
            }

            string source = Trim(deadLetter.Source, 64);
            if (string.IsNullOrWhiteSpace(source))
            {
                throw new RadiologyIntegrationValidationException("Source is required: it says where the message came from.");
            }

            string payloadRef = Trim(deadLetter.PayloadRef, 512);
            if (string.IsNullOrWhiteSpace(payloadRef))
            {
                throw new RadiologyIntegrationValidationException(
                    "PayloadRef is required: the message body lives in a file, not in this table.");
            }

            actor = actor ?? RadiologyActor.System();

            using (RadiologyIntegrationDbContext db = NewContext())
            {
                EnsureEnabled(db, RadiologyFlagKeys.DeadLetter);
                ApplyAuditActor(db, actor);

                // The reference is content-addressed by the gateway, so a sender retrying a message we keep
                // refusing resolves to the same file. Without this the pile grows with every retry and an
                // operator sees the same failure thirty times.
                RadiologyIntegrationDeadLetter existing = db.DeadLetters
                    .FirstOrDefault(d => d.PayloadRef == payloadRef && d.ReplayedOn == null);

                if (existing != null)
                {
                    return ToDeadLetterDto(existing);
                }

                RadiologyIntegrationDeadLetter row = new RadiologyIntegrationDeadLetter
                {
                    Source = source,
                    PayloadRef = payloadRef,
                    Reason = Trim(deadLetter.Reason, 1024),
                    FirstFailedOn = DateTime.UtcNow
                };

                db.DeadLetters.Add(row);
                db.SaveChanges();

                return ToDeadLetterDto(row);
            }
        }

        /// <inheritdoc />
        public IList<DeadLetterDto> ListDeadLetters(bool includeReplayed, int take)
        {
            int pageSize = take < 1 ? 50 : (take > 200 ? 200 : take);

            using (RadiologyIntegrationDbContext db = NewContext())
            {
                EnsureEnabled(db, RadiologyFlagKeys.DeadLetter);

                IQueryable<RadiologyIntegrationDeadLetter> query = db.DeadLetters.AsNoTracking();

                if (!includeReplayed)
                {
                    query = query.Where(d => d.ReplayedOn == null);
                }

                return query
                    .OrderByDescending(d => d.FirstFailedOn)
                    .Take(pageSize)
                    .ToList()
                    .Select(ToDeadLetterDto)
                    .ToList();
            }
        }

        /// <inheritdoc />
        public DeadLetterResultDto MarkDeadLetterReplayed(long deadLetterId, string replayedBy, RadiologyActor actor)
        {
            if (deadLetterId <= 0)
            {
                throw new RadiologyIntegrationValidationException("A dead-letter id is required.");
            }

            string operatorName = Trim(replayedBy, 128);
            if (string.IsNullOrWhiteSpace(operatorName))
            {
                throw new RadiologyIntegrationValidationException(
                    "ReplayedBy is required: a manual replay of a clinical message has to name who did it.");
            }

            actor = actor ?? RadiologyActor.System();

            using (RadiologyIntegrationDbContext db = NewContext())
            {
                EnsureEnabled(db, RadiologyFlagKeys.DeadLetter);
                ApplyAuditActor(db, actor);

                RadiologyIntegrationDeadLetter row = db.DeadLetters
                    .FirstOrDefault(d => d.DeadLetterId == deadLetterId);

                if (row == null)
                {
                    throw new RadiologyIntegrationValidationException(
                        "Dead-letter row " + deadLetterId + " does not exist.");
                }

                if (row.ReplayedOn.HasValue)
                {
                    return new DeadLetterResultDto
                    {
                        DeadLetterId = row.DeadLetterId,
                        Replayed = false,
                        Message = "Already replayed on " + row.ReplayedOn.Value.ToString("u", CultureInfo.InvariantCulture)
                            + " by " + row.ReplayedBy + "; nothing was changed."
                    };
                }

                row.ReplayedOn = DateTime.UtcNow;
                row.ReplayedBy = operatorName;
                db.SaveChanges();

                return new DeadLetterResultDto
                {
                    DeadLetterId = row.DeadLetterId,
                    Replayed = true,
                    Message = "Replay recorded against " + row.PayloadRef + "."
                };
            }
        }

        /// <inheritdoc />
        public WorklistResultDto ListWorklist(WorklistQueryDto query)
        {
            if (query == null)
            {
                throw new RadiologyIntegrationValidationException("A worklist query is required.");
            }

            DateTime from = (query.FromDate ?? DateTime.Today).Date;
            DateTime to = (query.ToDate ?? from.AddDays(DefaultWorklistLookAheadDays)).Date;

            if (to < from)
            {
                throw new RadiologyIntegrationValidationException(
                    "ToDate is before FromDate: a worklist window has to move forwards.");
            }

            int windowDays = (int)(to - from).TotalDays + 1;
            if (windowDays > MaxWorklistWindowDays)
            {
                throw new RadiologyIntegrationValidationException(
                    "A worklist window of " + windowDays.ToString(CultureInfo.InvariantCulture)
                    + " days is wider than the " + MaxWorklistWindowDays.ToString(CultureInfo.InvariantCulture)
                    + "-day maximum. A modality that asks for a year is asking the clinical database to scan a year.");
            }

            int take = query.Take <= 0 ? DefaultWorklistTake : Math.Min(query.Take, MaxWorklistTake);

            using (RadiologyIntegrationDbContext db = NewContext())
            {
                EnsureEnabled(db, RadiologyFlagKeys.Worklist);

                // An accession that does not name a requisition is not an error: a modality probing for
                // an order the EMR does not have gets an empty list, which is what C-FIND success with
                // no matches means. A typo therefore looks like "not scheduled", never like a failure.
                int? requisitionId = null;
                if (!string.IsNullOrWhiteSpace(query.AccessionNumber))
                {
                    requisitionId = TryParseAccession(query.AccessionNumber);
                    if (!requisitionId.HasValue)
                    {
                        return new WorklistResultDto { AppliedFromDate = from, AppliedToDate = to };
                    }
                }

                List<SqlParameter> parameters = new List<SqlParameter>
                {
                    new SqlParameter("@from", from),
                    new SqlParameter("@to", to.AddDays(1)),
                    new SqlParameter("@scan", MaxWorklistScanRows)
                };

                string where = " WHERE r.IsActive = 1"
                               + " AND ISNULL(r.IsScanned, 0) = 0"
                               + " AND r.BillCancelledOn IS NULL"
                               + " AND r.ImagingDate >= @from AND r.ImagingDate < @to";

                if (requisitionId.HasValue)
                {
                    where += " AND r.ImagingRequisitionId = @requisitionId";
                    parameters.Add(new SqlParameter("@requisitionId", requisitionId.Value));
                }

                if (!string.IsNullOrWhiteSpace(query.PatientId))
                {
                    where += " AND p.PatientCode = @patientCode";
                    parameters.Add(new SqlParameter("@patientCode", query.PatientId.Trim()));
                }

                // The row cap is a table-protection limit, not a page size: it bounds what one C-FIND
                // can ask the clinical database to read. Modality filtering happens after the read
                // because the mapping is a rule over free text, not a column, so `Truncated` is
                // reported rather than silently shortening the schedule.
                string sql =
                    "SELECT TOP (@scan) r.ImagingRequisitionId AS ImagingRequisitionId,"
                    + " r.ImagingTypeName AS ImagingTypeName, r.ImagingItemName AS ImagingItemName,"
                    + " r.ProcedureCode AS ProcedureCode, r.ImagingDate AS ImagingDate, r.Urgency AS Urgency,"
                    + " r.PrescriberName AS PrescriberName, r.WardName AS WardName,"
                    + " r.PatientVisitId AS PatientVisitId, p.PatientCode AS PatientCode,"
                    + " p.FirstName AS FirstName, p.MiddleName AS MiddleName, p.LastName AS LastName,"
                    + " p.Gender AS Gender, p.DateOfBirth AS DateOfBirth"
                    + " FROM dbo.RAD_PatientImagingRequisition r"
                    + " LEFT JOIN dbo.PAT_Patient p ON p.PatientId = r.PatientId"
                    + where
                    + " ORDER BY r.ImagingDate ASC, r.ImagingRequisitionId ASC";

                List<WorklistRow> rows = db.Database.SqlQuery<WorklistRow>(sql, parameters.ToArray()).ToList();

                WorklistResultDto result = new WorklistResultDto
                {
                    AppliedFromDate = from,
                    AppliedToDate = to,
                    Truncated = rows.Count >= MaxWorklistScanRows
                };

                string wantedModality = string.IsNullOrWhiteSpace(query.Modality)
                    ? null
                    : query.Modality.Trim().ToUpperInvariant();

                foreach (WorklistRow row in rows)
                {
                    string modality;
                    if (!RadiologyModalityMap.TryResolve(row.ImagingTypeName, row.ProcedureCode, out modality))
                    {
                        // Counted, not dropped quietly: the order exists and is scheduled, and someone
                        // has to fix the master data before the room can see it.
                        result.UnmappedModalityCount++;
                        continue;
                    }

                    if (wantedModality != null && !string.Equals(modality, wantedModality, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    result.Items.Add(ToWorklistItem(row, modality));

                    if (result.Items.Count >= take)
                    {
                        break;
                    }
                }

                return result;
            }
        }

        /// <inheritdoc />
        public IntegrationHealthDto GetHealth()
        {
            IntegrationHealthDto health = new IntegrationHealthDto
            {
                GeneratedOn = DateTime.UtcNow
            };

            using (RadiologyIntegrationDbContext db = NewContext())
            {
                try
                {
                    Dictionary<string, bool> flags = ReadFlags(db);
                    foreach (string key in RadiologyFlagKeys.All)
                    {
                        health.Flags[key] = flags.TryGetValue(key, out bool value) && value;
                    }

                    health.IntegrationEnabled = health.Flags[RadiologyFlagKeys.IntegrationEnabled];
                }
                catch (Exception ex)
                {
                    health.Flags[RadiologyFlagKeys.IntegrationEnabled] = false;
                    health.Notes.Add("Feature flags could not be read (" + ex.GetType().Name + ").");
                }

                try
                {
                    health.StudyCount = db.Studies.AsNoTracking().Count();
                    health.UnmatchedCount = db.UnmatchedStudies.AsNoTracking()
                        .Count(u => u.ResolvedStudyIndexId == null);
                    health.OutboxPendingCount = db.Outbox.AsNoTracking()
                        .Count(o => o.State != RadiologyConstants.OutboxStateSent);
                    health.DeadLetterCount = db.DeadLetters.AsNoTracking().Count();
                    health.LastMessageOn = db.MessageLog.AsNoTracking()
                        .OrderByDescending(m => m.FirstSeenOn)
                        .Select(m => (DateTime?)m.FirstSeenOn)
                        .FirstOrDefault();
                    health.DatabaseReachable = true;
                }
                catch (Exception ex)
                {
                    health.DatabaseReachable = false;
                    health.Notes.Add(
                        "Integration tables are not reachable (" + ex.GetType().Name +
                        "). Apply Database/Incremental/RAD_INT_001_tables.sql to the EMR database.");
                }

                if (!health.IntegrationEnabled)
                {
                    health.Notes.Add("Master flag " + RadiologyFlagKeys.IntegrationEnabled + " is off; every integration path is closed.");
                }

                return health;
            }
        }

        // ------------------------------------------------------------------------------------
        // Internals
        // ------------------------------------------------------------------------------------

        private StudyRegistrationResultDto UpsertStudy(
            RadiologyIntegrationDbContext db,
            StudyRegistrationDto dto,
            string studyUid,
            RadiologyActor actor)
        {
            DateTime now = DateTime.UtcNow;
            string storageBackend = string.IsNullOrWhiteSpace(dto.StorageBackend)
                ? RadiologyConstants.StorageBackendPacs
                : dto.StorageBackend.Trim().ToUpperInvariant();

            RadiologyIntegrationStudy existing = db.Studies
                .FirstOrDefault(s => s.StudyInstanceUID == studyUid);

            if (existing != null)
            {
                // Replay: keep identity and links, take the richer metadata, never duplicate a row.
                existing.SeriesCount = Max(existing.SeriesCount, dto.SeriesCount);
                existing.InstanceCount = Max(existing.InstanceCount, dto.InstanceCount);
                existing.PacsAeTitle = FirstNonEmpty(dto.PacsAeTitle, existing.PacsAeTitle);
                existing.StudyDescription = FirstNonEmpty(dto.StudyDescription, existing.StudyDescription);
                existing.Modality = FirstNonEmpty(dto.Modality, existing.Modality);
                existing.LastSyncedOn = now;
                existing.ModifiedBy = actor.Id;
                existing.ModifiedOn = now;

                db.SaveChanges();

                RadiologyIntegrationUnmatchedStudy openUnmatched = db.UnmatchedStudies
                    .AsNoTracking()
                    .FirstOrDefault(u => u.StudyInstanceUID == studyUid && u.ResolvedStudyIndexId == null);

                bool matchedOnReplay = existing.ImagingRequisitionId.HasValue;
                return new StudyRegistrationResultDto
                {
                    StudyIndexId = existing.StudyIndexId,
                    StudyInstanceUID = existing.StudyInstanceUID,
                    Created = false,
                    Matched = matchedOnReplay,
                    UnmatchedId = matchedOnReplay || openUnmatched == null ? (int?)null : openUnmatched.UnmatchedId,
                    LinkSource = matchedOnReplay ? RadiologyConstants.LinkSourceAccession : null,
                    Message = "Study already indexed; metadata reconciled."
                };
            }

            int? requisitionId = ResolveRequisitionId(db, dto);

            RadiologyIntegrationStudy study = new RadiologyIntegrationStudy
            {
                StudyInstanceUID = studyUid,
                AccessionNumber = ResolveAccession(dto, requisitionId),
                PatientVisitId = dto.PatientVisitId,
                ImagingRequisitionId = requisitionId,
                StudyDate = dto.StudyDate,
                StudyDateUtc = NormaliseToUtc(dto.StudyDate),
                Modality = Trim(dto.Modality, 16),
                StudyDescription = Trim(dto.StudyDescription, 256),
                SeriesCount = dto.SeriesCount,
                InstanceCount = dto.InstanceCount,
                StorageBackend = storageBackend,
                PacsAeTitle = Trim(dto.PacsAeTitle, 16),
                IsAvailable = storageBackend == RadiologyConstants.StorageBackendPacs,
                LastSyncedOn = now,
                CreatedBy = actor.Id,
                CreatedOn = now
            };

            string patientId = (dto.PatientId ?? string.Empty).Trim();
            bool hasPatientIdentity = patientId.Length > 0;

            if (requisitionId.HasValue && hasPatientIdentity)
            {
                study.PatientId = patientId;
                study.PatientIdIssuer = Trim(dto.PatientIdIssuer, 64);
            }

            db.Studies.Add(study);
            db.SaveChanges();

            RadiologyIntegrationUnmatchedStudy unmatchedRow = null;
            if (study.PatientId == null)
            {
                string reason = requisitionId.HasValue ? "NO_PATIENT_ID" : (hasPatientIdentity ? "NO_ORDER" : "NO_PATIENT_ID");
                unmatchedRow = new RadiologyIntegrationUnmatchedStudy
                {
                    StudyInstanceUID = studyUid,
                    PatientIdRaw = Trim(dto.PatientId, 64),
                    PatientNameRaw = Trim(dto.PatientName, 256),
                    AccessionRaw = Trim(dto.AccessionNumber, 64),
                    Reason = reason,
                    ReceivedOn = now,
                    CreatedBy = actor.Id,
                    CreatedOn = now
                };
                db.UnmatchedStudies.Add(unmatchedRow);
            }
            else
            {
                db.StudyLinks.Add(new RadiologyIntegrationStudyLink
                {
                    StudyIndexId = study.StudyIndexId,
                    ImagingRequisitionId = requisitionId,
                    LinkSource = dto.ImagingRequisitionId.HasValue
                        ? RadiologyConstants.LinkSourceMwl
                        : RadiologyConstants.LinkSourceAccession,
                    CreatedBy = actor.Id,
                    CreatedOn = now
                });

                AddWorkflowEvent(db, requisitionId, "STUDY_LINKED", actor, now,
                    "Study " + studyUid + " registered and linked (" + study.AccessionNumber + ").");
            }

            db.SaveChanges();

            return new StudyRegistrationResultDto
            {
                StudyIndexId = study.StudyIndexId,
                StudyInstanceUID = study.StudyInstanceUID,
                Created = true,
                Matched = study.PatientId != null,
                UnmatchedId = unmatchedRow == null ? (int?)null : unmatchedRow.UnmatchedId,
                LinkSource = study.PatientId == null
                    ? null
                    : (dto.ImagingRequisitionId.HasValue
                        ? RadiologyConstants.LinkSourceMwl
                        : RadiologyConstants.LinkSourceAccession),
                Message = study.PatientId == null
                    ? "Study indexed without an order; queued for manual matching."
                    : "Study indexed and linked to requisition " + requisitionId + "."
            };
        }

        /// <summary>
        /// Resolves the requisition a study fulfils. Only two sources are trusted: an explicit id
        /// from the gateway (worklist), or an accession of the form <c>RAD-{id:D8}</c> that exists.
        /// Anything else is left unmatched rather than guessed at.
        /// </summary>
        private static int? ResolveRequisitionId(RadiologyIntegrationDbContext db, StudyRegistrationDto dto)
        {
            if (dto.ImagingRequisitionId.HasValue && RequisitionExists(db, dto.ImagingRequisitionId.Value))
            {
                return dto.ImagingRequisitionId.Value;
            }

            string accession = (dto.AccessionNumber ?? string.Empty).Trim();
            if (accession.StartsWith(RadiologyConstants.AccessionPrefix, StringComparison.OrdinalIgnoreCase))
            {
                string digits = accession.Substring(RadiologyConstants.AccessionPrefix.Length);
                if (int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out int parsed)
                    && RequisitionExists(db, parsed))
                {
                    return parsed;
                }
            }

            return null;
        }

        private static bool RequisitionExists(RadiologyIntegrationDbContext db, int requisitionId)
        {
            if (requisitionId <= 0)
            {
                return false;
            }

            // Parameterised scalar query: the integration project deliberately does not reference
            // the legacy ServerModel, so the requisition is probed rather than materialised.
            int count = db.Database.SqlQuery<int>(
                "SELECT COUNT(1) FROM RAD_PatientImagingRequisition WHERE ImagingRequisitionId = @requisitionId",
                new SqlParameter("@requisitionId", requisitionId)).Single();

            return count > 0;
        }

        /// <summary>
        /// One scheduled order as the worklist SQL returns it. A plain row type because EF6
        /// <c>SqlQuery</c> materialises into properties, and because the integration project must not
        /// reference the legacy ServerModel.
        /// </summary>
        private sealed class WorklistRow
        {
            public int ImagingRequisitionId { get; set; }
            public string ImagingTypeName { get; set; }
            public string ImagingItemName { get; set; }
            public string ProcedureCode { get; set; }
            public DateTime? ImagingDate { get; set; }
            public string Urgency { get; set; }
            public string PrescriberName { get; set; }
            public string WardName { get; set; }
            public int? PatientVisitId { get; set; }
            public string PatientCode { get; set; }
            public string FirstName { get; set; }
            public string MiddleName { get; set; }
            public string LastName { get; set; }
            public string Gender { get; set; }
            public DateTime? DateOfBirth { get; set; }
        }

        /// <summary>Turns one scheduled order into the worklist item the gateway maps to DICOM tags.</summary>
        private static WorklistItemDto ToWorklistItem(WorklistRow row, string modality)
        {
            string accession = RadiologyConstants.FormatAccession(row.ImagingRequisitionId);

            return new WorklistItemDto
            {
                ImagingRequisitionId = row.ImagingRequisitionId,
                AccessionNumber = accession,
                ScheduledProcedureStepId = Trim(accession + "-1", 16),
                PatientId = Trim(row.PatientCode, 64),
                PatientName = FormatDicomPersonName(row.LastName, row.FirstName, row.MiddleName),
                BirthDate = row.DateOfBirth.HasValue
                    ? row.DateOfBirth.Value.ToString("yyyyMMdd", CultureInfo.InvariantCulture)
                    : null,
                Sex = MapSex(row.Gender),
                Modality = modality,
                ImagingTypeName = Trim(row.ImagingTypeName, 64),
                ScheduledStart = row.ImagingDate ?? DateTime.MinValue,
                RequestedProcedureDescription = Trim(row.ImagingItemName, 64),
                RequestedProcedureId = Trim(accession, 16),
                ProcedureCode = Trim(row.ProcedureCode, 16),
                ReferringPhysicianName = FormatDicomPersonName(row.PrescriberName, null, null),
                Priority = MapPriority(row.Urgency),
                Location = Trim(row.WardName, 16),
                AdmissionId = row.PatientVisitId.HasValue
                    ? row.PatientVisitId.Value.ToString(CultureInfo.InvariantCulture)
                    : null
            };
        }

        /// <summary>
        /// Writes a DICOM person name as <c>Family^Given^Middle</c>, dropping placeholder values the
        /// EMR uses for "unknown" (a literal <c>.</c> is the shipped default for a missing last name).
        /// </summary>
        /// <remarks>
        /// Empty components are kept as empty positions rather than collapsed, so <c>.|Test|</c> becomes
        /// <c>^Test</c> — "given name Test, family name not recorded" — instead of <c>Test</c>, which a
        /// DICOM reader would print as a family name that the patient does not have.
        /// </remarks>
        private static string FormatDicomPersonName(string family, string given, string middle)
        {
            string[] parts = { CleanNamePart(family), CleanNamePart(given), CleanNamePart(middle) };

            int lastNonEmpty = -1;
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i].Length > 0)
                {
                    lastNonEmpty = i;
                }
            }

            if (lastNonEmpty < 0)
            {
                return null;
            }

            string joined = string.Join("^", parts, 0, lastNonEmpty + 1);

            // '=' separates name components inside a DICOM person name and '^' is the separator itself;
            // either one inside a value corrupts the parse. The EMR's free-text prescriber names can
            // contain both.
            joined = joined.Replace("^=", "^").Replace("=", " ");

            return Trim(joined, 64);
        }

        private static string CleanNamePart(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            string trimmed = value.Trim();
            if (trimmed == "." || trimmed == "-" || string.Equals(trimmed, "NA", StringComparison.OrdinalIgnoreCase)
                || string.Equals(trimmed, "N/A", StringComparison.OrdinalIgnoreCase))
            {
                return string.Empty;
            }

            return trimmed;
        }

        /// <summary>Maps the EMR's gender vocabulary to DICOM sex. Unrecognised values become <c>O</c>, never a guess.</summary>
        private static string MapSex(string gender)
        {
            if (string.IsNullOrWhiteSpace(gender))
            {
                return null;
            }

            string value = gender.Trim();

            if (value.StartsWith("M", StringComparison.OrdinalIgnoreCase))
            {
                return "M";
            }

            if (value.StartsWith("F", StringComparison.OrdinalIgnoreCase))
            {
                return "F";
            }

            return "O";
        }

        /// <summary>Maps the requisition's urgency to DICOM requested-procedure priority.</summary>
        private static string MapPriority(string urgency)
        {
            if (string.IsNullOrWhiteSpace(urgency))
            {
                return "ROUTINE";
            }

            string value = urgency.Trim();

            if (value.IndexOf("STAT", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "STAT";
            }

            if (value.IndexOf("URGENT", StringComparison.OrdinalIgnoreCase) >= 0
                || value.IndexOf("EMERG", StringComparison.OrdinalIgnoreCase) >= 0
                || value.IndexOf("HIGH", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "HIGH";
            }

            return "ROUTINE";
        }

        /// <summary>Parses <c>RAD-{id}</c>; null when the value is not that shape.</summary>
        private static int? TryParseAccession(string accession)
        {
            string value = (accession ?? string.Empty).Trim();

            if (!value.StartsWith(RadiologyConstants.AccessionPrefix, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            string digits = value.Substring(RadiologyConstants.AccessionPrefix.Length);

            if (int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out int parsed) && parsed > 0)
            {
                return parsed;
            }

            return null;
        }

        private static string ResolveAccession(StudyRegistrationDto dto, int? requisitionId)
        {
            string supplied = (dto.AccessionNumber ?? string.Empty).Trim();
            if (supplied.Length > 0)
            {
                // RIS-owned numbering (D1) is stored verbatim; the rule is bypassed, not branched on
                // at every call site.
                return Trim(supplied, 32);
            }

            return requisitionId.HasValue ? RadiologyConstants.FormatAccession(requisitionId.Value) : null;
        }

        private static void AddWorkflowEvent(
            RadiologyIntegrationDbContext db,
            int? imagingRequisitionId,
            string toState,
            RadiologyActor actor,
            DateTime occurredOn,
            string detail)
        {
            if (!imagingRequisitionId.HasValue)
            {
                return;
            }

            db.WorkflowEvents.Add(new RadiologyIntegrationWorkflowEvent
            {
                ImagingRequisitionId = imagingRequisitionId.Value,
                FromState = null,
                ToState = toState,
                Actor = actor.Name,
                ActorType = actor.ActorType,
                OccurredOn = occurredOn,
                Detail = Trim(detail, 1024)
            });
        }

        private void EnsureEnabled(RadiologyIntegrationDbContext db, string flagKey)
        {
            Dictionary<string, bool> flags = ReadFlags(db);

            if (!(flags.TryGetValue(RadiologyFlagKeys.IntegrationEnabled, out bool master) && master))
            {
                throw new RadiologyIntegrationDisabledException(RadiologyFlagKeys.IntegrationEnabled);
            }

            if (!(flags.TryGetValue(flagKey, out bool specific) && specific))
            {
                throw new RadiologyIntegrationDisabledException(flagKey);
            }
        }

        private Dictionary<string, bool> ReadFlags(RadiologyIntegrationDbContext db)
        {
            if (_flagCache != null)
            {
                return _flagCache;
            }

            Dictionary<string, bool> flags = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

            List<RadiologyIntegrationCfgParameter> rows = db.CfgParameters
                .AsNoTracking()
                .Where(p => p.ParameterGroupName == RadiologyFlagKeys.ParameterGroup)
                .ToList();

            foreach (RadiologyIntegrationCfgParameter row in rows)
            {
                if (!string.IsNullOrWhiteSpace(row.ParameterName))
                {
                    flags[row.ParameterName.Trim()] = ParseFlagValue(row.ParameterValue);
                }
            }

            _flagCache = flags;
            return _flagCache;
        }

        private static bool ParseFlagValue(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            string trimmed = value.Trim();
            if (trimmed == "1")
            {
                return true;
            }

            if (trimmed == "0")
            {
                return false;
            }

            return bool.TryParse(trimmed, out bool parsed) && parsed;
        }

        private void ApplyAuditActor(RadiologyIntegrationDbContext db, RadiologyActor actor)
        {
            if (!_auditEnabled || actor == null)
            {
                return;
            }

            // Same custom fields the rest of the application writes, so a reviewer can query one
            // audit table without knowing which module produced the row.
            db.AddAuditCustomField("ChangedByUserId", actor.Id);
            db.AddAuditCustomField("ChangedByUserName", actor.Name);
        }

        private RadiologyIntegrationDbContext NewContext()
        {
            return new RadiologyIntegrationDbContext(_connectionString);
        }

        private static StudyIndexDto ToStudyIndexDto(RadiologyIntegrationStudy row)
        {
            return new StudyIndexDto
            {
                StudyIndexId = row.StudyIndexId,
                StudyInstanceUID = row.StudyInstanceUID,
                AccessionNumber = row.AccessionNumber,
                PatientId = row.PatientId,
                PatientIdIssuer = row.PatientIdIssuer,
                PatientVisitId = row.PatientVisitId,
                ImagingRequisitionId = row.ImagingRequisitionId,
                StudyDate = row.StudyDate,
                Modality = row.Modality,
                StudyDescription = row.StudyDescription,
                SeriesCount = row.SeriesCount,
                InstanceCount = row.InstanceCount,
                StorageBackend = row.StorageBackend,
                PacsAeTitle = row.PacsAeTitle,
                IsAvailable = row.IsAvailable,
                LastSyncedOn = row.LastSyncedOn
            };
        }

        private static UnmatchedStudyDto ToUnmatchedDto(RadiologyIntegrationUnmatchedStudy row)
        {
            return new UnmatchedStudyDto
            {
                UnmatchedId = row.UnmatchedId,
                StudyInstanceUID = row.StudyInstanceUID,
                PatientIdRaw = row.PatientIdRaw,
                PatientNameRaw = row.PatientNameRaw,
                AccessionRaw = row.AccessionRaw,
                Reason = row.Reason,
                ReceivedOn = row.ReceivedOn,
                ResolvedStudyIndexId = row.ResolvedStudyIndexId
            };
        }

        /// <summary>
        /// Maps a report status to the three HL7 codes this interface accepts, or null when it cannot.
        /// </summary>
        /// <remarks>
        /// Refusing an unknown status is the point: HL7 has <c>F</c>, <c>P</c>, <c>C</c> and a few
        /// partial-result codes, and guessing which one a caller meant would put a status on a result
        /// that nobody asserted.
        /// </remarks>
        private static string NormaliseReportStatus(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            string trimmed = value.Trim().ToUpperInvariant();
            return trimmed == "F" || trimmed == "P" || trimmed == "C" ? trimmed : null;
        }

        /// <summary>
        /// Builds the dedupe key for one report version: accession, study, status and signature time.
        /// </summary>
        /// <remarks>
        /// A re-sign of the same version produces the same key and is not sent twice; an amendment
        /// carries a new signature time and becomes its own message, which is what a corrected result
        /// has to be.
        /// </remarks>
        private static string BuildResultIdempotencyKey(
            string accession,
            string studyUid,
            string status,
            DateTime? signedOn)
        {
            string signature = signedOn.HasValue
                ? signedOn.Value.ToUniversalTime().ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture)
                : "UNSIGNED";

            return "ORU_R01-" + accession + "-" + studyUid + "-" + status + "-" + signature;
        }

        /// <summary>
        /// When a row that failed its <paramref name="attemptCount"/>-th attempt becomes due again.
        /// </summary>
        /// <remarks>
        /// The plan's ladder is 1 minute doubling to an hour. It is capped at an hour rather than a
        /// day because a result a day late has no clinical value: parking it as DEAD_LETTER, where an
        /// operator sees it, is more honest than retrying quietly until it is irrelevant.
        /// </remarks>
        private static DateTime NextAttemptAfter(DateTime nowUtc, int attemptCount)
        {
            int exponent = attemptCount < 1 ? 0 : Math.Min(6, attemptCount - 1);
            int minutes = Math.Min(60, 1 << exponent);
            return nowUtc.AddMinutes(minutes);
        }

        /// <summary>
        /// Failure text for the operator: the peer's code and our reason, never patient data.
        /// </summary>
        private static string DescribeFailure(OutboxOutcomeDto outcome)
        {
            string error = (outcome.Error ?? string.Empty).Trim();
            string ack = (outcome.AckCode ?? string.Empty).Trim();

            if (ack.Length == 0)
            {
                return error.Length == 0 ? "No reason was reported." : error;
            }

            return error.Length == 0 ? "ACK " + ack : "ACK " + ack + ": " + error;
        }

        private static OutboxItemDto ToOutboxItemDto(RadiologyIntegrationOutbox row)
        {
            return new OutboxItemDto
            {
                OutboxId = row.OutboxId,
                Destination = row.Destination,
                PayloadType = row.PayloadType,
                PayloadJson = row.PayloadJson,
                IdempotencyKey = row.IdempotencyKey,
                AttemptCount = row.AttemptCount,
                NextAttemptOn = row.NextAttemptOn
            };
        }

        private static DeadLetterDto ToDeadLetterDto(RadiologyIntegrationDeadLetter row)
        {
            return new DeadLetterDto
            {
                DeadLetterId = row.DeadLetterId,
                Source = row.Source,
                PayloadRef = row.PayloadRef,
                Reason = row.Reason,
                FirstFailedOn = row.FirstFailedOn,
                ReplayedOn = row.ReplayedOn,
                ReplayedBy = row.ReplayedBy
            };
        }
        /// <summary>
        /// Resolves the order an inbound result answers, refusing anything it cannot verify.
        /// </summary>
        /// <remarks>
        /// The same rule as study registration: only an accession of the form <c>RAD-{id}</c> that names a
        /// requisition which actually exists is trusted. A result filed against a guessed order is worse
        /// than one refused, because it silently attaches a radiologist's words to the wrong patient.
        /// </remarks>
        private static int ResolveRequisitionForReport(RadiologyIntegrationDbContext db, string accession)
        {
            string value = (accession ?? string.Empty).Trim();

            if (value.Length == 0)
            {
                throw new RadiologyIntegrationValidationException(
                    "AccessionNumber is required: it names the order this result answers.");
            }

            // One parser for every accession in this project: a second copy is how two paths end up
            // disagreeing about whether RAD-42 and RAD-00000042 name the same order.
            int? parsedId = TryParseAccession(value);
            if (parsedId.HasValue && RequisitionExists(db, parsedId.Value))
            {
                return parsedId.Value;
            }

            throw new RadiologyIntegrationValidationException(
                "Accession '" + value + "' does not name an existing requisition (expected "
                + RadiologyConstants.AccessionPrefix + "{id}). A result filed against a guessed order is worse than one refused.");
        }

        /// <summary>
        /// Writes the result into the legacy report row the radiology screens read, and says what it did.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Three cases, and the third is the one that matters: an existing row already marked <c>final</c>
        /// is never overwritten. A signed report is a clinical record, so an incoming correction is kept
        /// as a revision in <c>RAD_INT_InboundReport</c> and left for a human to apply.
        /// </para>
        /// <para>
        /// The row is always created as <c>pending</c> even when the sender asserted <c>F</c>: Q2 makes the
        /// EMR the owner of report status, so an external system may propose a conclusion but not sign it.
        /// What the sender claimed is kept verbatim on the revision row.
        /// </para>
        /// <para>
        /// Raw SQL rather than the legacy entity because this project must not depend on the legacy model;
        /// the column contract is the one the legacy controller itself writes.
        /// </para>
        /// </remarks>
        private static string ProjectToLegacyReport(
            RadiologyIntegrationDbContext db,
            int requisitionId,
            string text,
            int actorId)
        {
            DateTime now = DateTime.UtcNow;

            int existing = db.Database.SqlQuery<int>(
                "SELECT COUNT(1) AS Value FROM dbo.RAD_PatientImagingReport WHERE ImagingRequisitionId = @p0",
                requisitionId).Single();

            if (existing == 0)
            {
                int inserted = db.Database.ExecuteSqlCommand(
                    "INSERT INTO dbo.RAD_PatientImagingReport " +
                    "(ImagingRequisitionId, PatientId, ImagingItemId, ImagingItemName, ImagingTypeId, " +
                    " ImagingTypeName, PrescriberId, PrescriberName, ReportText, CreatedOn, OrderStatus, PrintCount) " +
                    "SELECT r.ImagingRequisitionId, r.PatientId, r.ImagingItemId, ISNULL(r.ImagingItemName, ''), " +
                    "       r.ImagingTypeId, r.ImagingTypeName, r.PrescriberId, r.PrescriberName, " +
                    "       @p1, @p2, 'pending', 0 " +
                    "  FROM dbo.RAD_PatientImagingRequisition r WHERE r.ImagingRequisitionId = @p0",
                    requisitionId,
                    text,
                    now);

                return inserted > 0
                    ? "legacy report row created as pending"
                    : "no requisition row to project onto, so only the revision was stored";
            }

            int updated = db.Database.ExecuteSqlCommand(
                "UPDATE dbo.RAD_PatientImagingReport " +
                "   SET ReportText = @p1, ModifiedOn = @p2, ModifiedBy = @p3 " +
                " WHERE ImagingRequisitionId = @p0 AND ISNULL(OrderStatus, '') <> 'final'",
                requisitionId,
                text,
                now,
                actorId);

            return updated > 0
                ? "legacy report text updated"
                : "legacy report is final, so it was left untouched and the revision is kept for amendment";
        }

        private static DateTime? NormaliseToUtc(DateTime? value)
        {
            if (!value.HasValue)
            {
                return null;
            }

            DateTime local = value.Value;
            if (local.Kind == DateTimeKind.Utc)
            {
                return local;
            }

            // DICOM DA/TM carry no zone; the modality is configured for local time by convention.
            return DateTime.SpecifyKind(local, DateTimeKind.Local).ToUniversalTime();
        }

        private static int? Max(int? current, int? incoming)
        {
            if (!incoming.HasValue)
            {
                return current;
            }

            return !current.HasValue || incoming.Value > current.Value ? incoming : current;
        }

        private static string FirstNonEmpty(string preferred, string fallback)
        {
            return string.IsNullOrWhiteSpace(preferred) ? fallback : preferred.Trim();
        }

        private static string Trim(string value, int maxLength)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            string trimmed = value.Trim();
            return trimmed.Length <= maxLength ? trimmed : trimmed.Substring(0, maxLength);
        }
    }
}
