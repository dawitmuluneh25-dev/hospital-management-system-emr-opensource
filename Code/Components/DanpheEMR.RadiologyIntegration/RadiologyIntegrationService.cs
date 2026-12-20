using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Data.SqlClient;
using System.Globalization;
using System.Linq;
using DanpheEMR.Contracts.Radiology;
using DanpheEMR.RadiologyIntegration.Entities;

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
