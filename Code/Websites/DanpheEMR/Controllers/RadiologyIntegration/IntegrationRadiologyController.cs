using System;
using System.Globalization;
using DanpheEMR.CommonTypes;
using DanpheEMR.Contracts.Radiology;
using DanpheEMR.Filters;
using DanpheEMR.RadiologyIntegration;
using Microsoft.AspNetCore.Mvc;
using Serilog;

namespace DanpheEMR.Controllers.RadiologyIntegration
{
    /// <summary>
    /// Machine-to-machine endpoints the Radiology Integration Gateway calls (plan §8.2).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why <see cref="Controller"/> and not <c>CommonController</c>:</b> the plan's illustrative
    /// shape inherits <c>CommonController</c>, but that base class carries <c>[DanpheDataFilter]</c>,
    /// which parses a <c>currentUser</c> claim out of the user JWT and returns "Unauthorized Access"
    /// when it is absent. A gateway token has no <c>currentUser</c> claim, so every machine call would
    /// fail before reaching the action. Rather than change a filter the rest of the application
    /// depends on, these endpoints derive from <see cref="Controller"/> and build the house envelope
    /// (<c>DanpheHTTPResponse&lt;T&gt;</c>) themselves. Recorded in the decision log.
    /// </para>
    /// <para>
    /// They also never touch the session: identity is the service token validated by
    /// <see cref="ServiceIdentityAttribute"/>.
    /// </para>
    /// <para>
    /// Every action is flag-gated inside the service, so with the shipped defaults (flags off) each
    /// call returns 503 and writes nothing.
    /// </para>
    /// </remarks>
    [Route("api/Integration/Radiology")]
    [ServiceIdentity]
    public class IntegrationRadiologyController : Controller
    {
        private const string IntegrationName = "RADIOLOGY";

        private readonly IRadiologyIntegrationService _service;

        /// <summary>Creates the controller.</summary>
        /// <param name="service">Integration domain service (Phase 1 surface).</param>
        public IntegrationRadiologyController(IRadiologyIntegrationService service)
        {
            if (service == null)
            {
                throw new ArgumentNullException(nameof(service));
            }

            _service = service;
        }

        /// <summary>
        /// Registers a received study in the index. Idempotent on <c>StudyInstanceUID</c>: a replay
        /// reconciles metadata and returns the existing row instead of creating a duplicate.
        /// </summary>
        /// <param name="study">Study metadata (no pixel data).</param>
        [HttpPost("studies")]
        [ServiceIdentity(RequiredScopes = new[] { RadiologyScopes.IntegrationWrite })]
        public IActionResult RegisterStudy([FromBody] StudyRegistrationDto study)
        {
            return Execute(() => _service.RegisterStudy(study, CurrentActor), "RegisterStudy");
        }

        /// <summary>
        /// Records an inbound ADT message in the interface log. Idempotent on <c>ControlId</c>.
        /// </summary>
        /// <param name="message">The message as the gateway read it.</param>
        /// <remarks>
        /// This records the message and what the sender claimed about the patient; it does not change
        /// <c>PAT_Patient</c>. Demographic authority (HIS or EMR) is an unsigned decision, and a wrong
        /// overwrite of a patient's name is a clinical-record defect, not an integration one.
        /// </remarks>
        [HttpPost("adt")]
        [ServiceIdentity(RequiredScopes = new[] { RadiologyScopes.IntegrationWrite })]
        public IActionResult RecordAdt([FromBody] AdtMessageDto message)
        {
            return Execute(() => _service.RecordAdt(message, CurrentActor), "RecordAdt");
        }

        /// <summary>
        /// Parks a message the gateway refused, so a NAK becomes replayable.
        /// </summary>
        /// <param name="deadLetter">Reference to the stored message, its source and the reason.</param>
        [HttpPost("deadletter")]
        [ServiceIdentity(RequiredScopes = new[] { RadiologyScopes.IntegrationWrite })]
        public IActionResult RecordDeadLetter([FromBody] DeadLetterDto deadLetter)
        {
            return Execute(() => _service.RecordDeadLetter(deadLetter, CurrentActor), "RecordDeadLetter");
        }

        /// <summary>Lists parked messages, newest first.</summary>
        /// <param name="includeReplayed">Include messages already dealt with.</param>
        /// <param name="take">Maximum rows.</param>
        [HttpGet("deadletter")]
        [ServiceIdentity(RequiredScopes = new[] { RadiologyScopes.IntegrationRead })]
        public IActionResult ListDeadLetters([FromQuery] bool includeReplayed = false, [FromQuery] int take = 50)
        {
            return Execute(() => _service.ListDeadLetters(includeReplayed, take), "ListDeadLetters");
        }

        /// <summary>
        /// Marks a parked message as replayed by a named operator.
        /// </summary>
        /// <param name="deadLetterId">Row to mark.</param>
        /// <param name="replayedBy">Name of the operator; audited.</param>
        [HttpPost("deadletter/{deadLetterId:long}/replayed")]
        [ServiceIdentity(RequiredScopes = new[] { RadiologyScopes.IntegrationWrite })]
        public IActionResult MarkDeadLetterReplayed(long deadLetterId, [FromQuery] string replayedBy)
        {
            return Execute(
                () => _service.MarkDeadLetterReplayed(deadLetterId, replayedBy, CurrentActor),
                "MarkDeadLetterReplayed");
        }

        /// <summary>
        /// Records an inbound external result (ORU^R01) as a revision against its order.
        /// </summary>
        /// <param name="report">The result as the gateway read it.</param>
        /// <remarks>
        /// Revisions are stored in <c>RAD_INT_InboundReport</c>, not in the legacy report row: that table
        /// is one row per requisition and cannot hold a sequence, and altering it is out of scope. The
        /// legacy row is left untouched by this endpoint, so an external result is recorded but not yet
        /// displayed — the projection is a separate, reviewable change.
        /// </remarks>
        [HttpPost("reports")]
        [ServiceIdentity(RequiredScopes = new[] { RadiologyScopes.IntegrationWrite })]
        public IActionResult RecordReport([FromBody] ReportIntakeDto report)
        {
            return Execute(() => _service.RecordReport(report, CurrentActor), "RecordReport");
        }

        /// <summary>
        /// Queues a result for delivery to the RIS/HIS. Idempotent per report version.
        /// </summary>
        /// <param name="result">The result to deliver.</param>
        /// <param name="destination">Logical destination; defaults to <c>RIS</c>.</param>
        /// <remarks>
        /// This is the producer half of outbound HL7: it writes a row and returns. Nothing is sent from
        /// inside the request, because a signing transaction must not wait on a network round trip.
        /// The report status is whatever the caller asserts — this endpoint does not decide that a
        /// report is final.
        /// </remarks>
        [HttpPost("outbox")]
        [ServiceIdentity(RequiredScopes = new[] { RadiologyScopes.IntegrationWrite })]
        public IActionResult EnqueueResult([FromBody] ResultDeliveryDto result, [FromQuery] string destination = null)
        {
            return Execute(() => _service.EnqueueResult(result, destination, CurrentActor), "EnqueueResult");
        }

        /// <summary>
        /// Lists outbox rows that are due for delivery, oldest first.
        /// </summary>
        /// <param name="take">Maximum rows; clamped to 1..100.</param>
        [HttpGet("outbox")]
        [ServiceIdentity(RequiredScopes = new[] { RadiologyScopes.IntegrationRead })]
        public IActionResult ListOutbox([FromQuery] int take = 20)
        {
            return Execute(() => _service.ListOutbox(take, DateTime.UtcNow), "ListOutbox");
        }

        /// <summary>
        /// Records what the sender did with one row: delivered, worth another attempt, or out of retries.
        /// </summary>
        /// <param name="outboxId">Row in <c>RAD_INT_Outbox</c>, taken from the route.</param>
        /// <param name="outcome">The verdict.</param>
        [HttpPost("outbox/{outboxId:long}/outcome")]
        [ServiceIdentity(RequiredScopes = new[] { RadiologyScopes.IntegrationWrite })]
        public IActionResult ReportOutboxOutcome(long outboxId, [FromBody] OutboxOutcomeDto outcome)
        {
            if (outcome != null)
            {
                // The route is authoritative: a body that disagrees with the path is a bug in the
                // caller, and silently preferring either one would hide it.
                outcome.OutboxId = outboxId;
            }

            return Execute(() => _service.ReportOutboxOutcome(outcome, CurrentActor), "ReportOutboxOutcome");
        }

        /// <summary>
        /// Replays a dead-lettered row. Refuses rows that were already delivered or are still pending.
        /// </summary>
        /// <param name="outboxId">Row in <c>RAD_INT_Outbox</c>.</param>
        [HttpPost("outbox/{outboxId:long}/requeue")]
        [ServiceIdentity(RequiredScopes = new[] { RadiologyScopes.IntegrationWrite })]
        public IActionResult RequeueOutbox(long outboxId)
        {
            return Execute(() => _service.RequeueOutbox(outboxId, CurrentActor), "RequeueOutbox");
        }

        /// <summary>Reads one index row by study UID.</summary>
        /// <param name="studyInstanceUid">DICOM (0020,000D).</param>
        [HttpGet("studies/{studyInstanceUid}")]
        [ServiceIdentity(RequiredScopes = new[] { RadiologyScopes.IntegrationRead })]
        public IActionResult GetStudy(string studyInstanceUid)
        {
            return Execute(() => _service.GetStudy(studyInstanceUid), "GetStudy");
        }

        /// <summary>
        /// Pages through index rows for reconciliation against the archive.
        /// </summary>
        /// <param name="afterId">Exclusive <c>StudyIndexId</c> cursor; 0 starts at the beginning.</param>
        /// <param name="take">Page size, clamped to 1..500.</param>
        /// <remarks>
        /// Keyset paging rather than an offset: a reconciliation sweep must not skip rows that are
        /// registered while it is still reading.
        /// </remarks>
        [HttpGet("studies")]
        [ServiceIdentity(RequiredScopes = new[] { RadiologyScopes.IntegrationRead })]
        public IActionResult ListStudies([FromQuery] long afterId = 0, [FromQuery] int take = 200)
        {
            return Execute(() => _service.ListStudies(afterId, take), "ListStudies");
        }

        /// <summary>
        /// Scheduled imaging orders for a modality worklist, oldest first.
        /// </summary>
        /// <param name="modality">DICOM modality code the caller wants; omit for every room.</param>
        /// <param name="from">First local date, <c>yyyy-MM-dd</c>. Defaults to today.</param>
        /// <param name="to">Last local date, <c>yyyy-MM-dd</c>, inclusive.</param>
        /// <param name="accession">Exact accession, <c>RAD-{id}</c>.</param>
        /// <param name="patientId">Exact hospital patient code.</param>
        /// <param name="take">Maximum items, clamped to 1..500.</param>
        /// <remarks>
        /// Dates are strings rather than <c>DateTime</c> parameters so a malformed value is a 400 that
        /// names the field, instead of a model-binding default of <c>0001-01-01</c> that silently
        /// returns an empty schedule.
        /// </remarks>
        [HttpGet("worklist")]
        [ServiceIdentity(RequiredScopes = new[] { RadiologyScopes.IntegrationRead })]
        public IActionResult ListWorklist(
            [FromQuery] string modality = null,
            [FromQuery] string from = null,
            [FromQuery] string to = null,
            [FromQuery] string accession = null,
            [FromQuery] string patientId = null,
            [FromQuery] int take = 100)
        {
            DateTime? fromDate;
            DateTime? toDate;

            if (!TryParseLocalDate(from, out fromDate, "from") || !TryParseLocalDate(to, out toDate, "to"))
            {
                return BadRequestEnvelope("from and to must be calendar dates in yyyy-MM-dd form.");
            }

            WorklistQueryDto query = new WorklistQueryDto
            {
                Modality = modality,
                FromDate = fromDate,
                ToDate = toDate,
                AccessionNumber = accession,
                PatientId = patientId,
                Take = take
            };

            return Execute(() => _service.ListWorklist(query), "ListWorklist");
        }

        /// <summary>
        /// Integration health and backlog summary. Read-only and never flag-gated, so a gateway can
        /// always learn *why* its other calls are being refused.
        /// </summary>
        [HttpGet("health")]
        [ServiceIdentity(RequiredScopes = new[] { RadiologyScopes.IntegrationHealth })]
        public IActionResult Health()
        {
            return Execute(() => _service.GetHealth(), "Health");
        }

        // ------------------------------------------------------------------------------------

        private RadiologyActor CurrentActor
        {
            get
            {
                object actorName;
                if (HttpContext.Items.TryGetValue(ServiceIdentityAttribute.HttpContextItemKey, out actorName))
                {
                    return RadiologyActor.Service(actorName as string);
                }

                return RadiologyActor.Service(null);
            }
        }

        private string CorrelationId
        {
            get
            {
                string supplied = Request.Headers[RadiologyConstants.CorrelationIdHeader];
                return string.IsNullOrWhiteSpace(supplied)
                    ? Guid.NewGuid().ToString("N")
                    : supplied.Trim();
            }
        }

        /// <summary>
        /// Parses a <c>yyyy-MM-dd</c> query value as a hospital-local calendar date.
        /// </summary>
        /// <param name="value">Raw query value; empty means "not supplied".</param>
        /// <param name="parsed">The date when this returns true.</param>
        /// <param name="field">Field name, used in the log line rather than in the response.</param>
        private bool TryParseLocalDate(string value, out DateTime? parsed, string field)
        {
            parsed = null;

            if (string.IsNullOrWhiteSpace(value))
            {
                return true;
            }

            if (DateTime.TryParseExact(
                value.Trim(),
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out DateTime date))
            {
                parsed = date.Date;
                return true;
            }

            Log.ForContext("Interface", IntegrationName)
                .Warning("Worklist query rejected: {Field}='{Value}' is not yyyy-MM-dd.", field, value);

            return false;
        }

        /// <summary>House envelope for a request rejected before the service is called.</summary>
        private IActionResult BadRequestEnvelope(string message)
        {
            string correlationId = CorrelationId;
            Response.Headers[RadiologyConstants.CorrelationIdHeader] = correlationId;

            return new ObjectResult(new DanpheHTTPResponse<object>
            {
                Status = "Failed",
                ErrorMessage = message
            })
            {
                StatusCode = 400
            };
        }

        private IActionResult Execute<T>(Func<T> action, string operation)
        {
            string correlationId = CorrelationId;
            Response.Headers[RadiologyConstants.CorrelationIdHeader] = correlationId;

            DanpheHTTPResponse<T> response = new DanpheHTTPResponse<T>();

            try
            {
                response.Results = action();
                response.Status = "OK";
                return Ok(response);
            }
            catch (RadiologyIntegrationDisabledException ex)
            {
                // Configuration, not a defect: 503 tells the gateway to stop rather than retry hard.
                Log.ForContext("Interface", IntegrationName)
                    .ForContext("CorrelationId", correlationId)
                    .Information("{Operation} refused: {Flag} is off.", operation, ex.FlagKey);

                response.Status = "Failed";
                response.ErrorMessage = ex.Message;
                return new ObjectResult(response) { StatusCode = 503 };
            }
            catch (RadiologyIntegrationValidationException ex)
            {
                Log.ForContext("Interface", IntegrationName)
                    .ForContext("CorrelationId", correlationId)
                    .Warning("{Operation} rejected: {Reason}", operation, ex.Message);

                response.Status = "Failed";
                response.ErrorMessage = ex.Message;
                return new ObjectResult(response) { StatusCode = 400 };
            }
            catch (Exception ex)
            {
                Log.ForContext("Interface", IntegrationName)
                    .ForContext("CorrelationId", correlationId)
                    .Error(ex, "{Operation} failed.", operation);

                response.Status = "Failed";
                response.ErrorMessage = "The integration request failed. Quote correlation id "
                                        + correlationId + " when reporting this.";
                return new ObjectResult(response) { StatusCode = 500 };
            }
        }
    }
}
