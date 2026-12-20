using System;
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
