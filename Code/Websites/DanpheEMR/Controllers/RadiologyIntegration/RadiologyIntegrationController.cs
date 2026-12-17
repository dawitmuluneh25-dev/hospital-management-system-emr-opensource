using System;
using System.Collections.Generic;
using DanpheEMR.Contracts.Radiology;
using DanpheEMR.Core.Configuration;
using DanpheEMR.RadiologyIntegration;
using DanpheEMR.Security;
using DanpheEMR.Utilities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace DanpheEMR.Controllers.RadiologyIntegration
{
    /// <summary>
    /// Session/JWT-authenticated read surface for the radiology integration: the admin health tile,
    /// the unmatched-study worklist and the workflow history (plan §8.1).
    /// </summary>
    /// <remarks>
    /// Inherits <c>CommonController</c> on purpose — these calls come from the SPA, which already
    /// sends the user JWT, so the inherited <c>[DanpheDataFilter]</c> and the session check are the
    /// correct gate here. The machine surface lives in
    /// <see cref="IntegrationRadiologyController"/>.
    /// </remarks>
    public class RadiologyIntegrationController : CommonController
    {
        private readonly IRadiologyIntegrationService _service;

        /// <summary>Creates the controller.</summary>
        /// <param name="service">Integration domain service.</param>
        /// <param name="config">Application configuration (base class needs the connection strings).</param>
        public RadiologyIntegrationController(IRadiologyIntegrationService service, IOptions<MyConfiguration> config)
            : base(config)
        {
            if (service == null)
            {
                throw new ArgumentNullException(nameof(service));
            }

            _service = service;
        }

        /// <summary>Connectivity and backlog summary for the admin screen.</summary>
        [HttpGet]
        [Route("health")]
        public IActionResult GetHealth()
        {
            return InvokeHttpGetFunction(() => _service.GetHealth());
        }

        /// <summary>Open entries in the unmatched-study worklist, oldest first.</summary>
        /// <param name="take">Maximum rows; the service clamps it to 1..200.</param>
        [HttpGet]
        [Route("unmatched")]
        public IActionResult GetUnmatched(int take = 50)
        {
            return InvokeHttpGetFunction<IList<UnmatchedStudyDto>>(() => _service.GetUnmatched(take));
        }

        /// <summary>
        /// Links an unmatched study to a patient/visit/requisition. The reason is mandatory and is
        /// written to the audit trail: a manual link must always be reviewable.
        /// </summary>
        /// <param name="unmatchedId">Row in <c>RAD_INT_UnmatchedStudy</c>.</param>
        /// <param name="request">Patient, optional visit/requisition and the reason.</param>
        [HttpPut]
        [Route("unmatched/{unmatchedId:long}/link")]
        public IActionResult LinkUnmatched(long unmatchedId, [FromBody] UnmatchedLinkRequestDto request)
        {
            if (unmatchedId > int.MaxValue)
            {
                return InvokeHttpPutFunction<StudyRegistrationResultDto>(
                    () => { throw new ArgumentOutOfRangeException(nameof(unmatchedId)); });
            }

            return InvokeHttpPutFunction(() => _service.LinkUnmatched(
                (int)unmatchedId,
                request,
                RadiologyActor.User(CurrentUserId, CurrentUserName)));
        }

        /// <summary>Current workflow state and history for a requisition.</summary>
        /// <param name="requisitionId">Requisition primary key.</param>
        [HttpGet]
        [Route("workflow/{requisitionId:int}")]
        public IActionResult GetWorkflowState(int requisitionId)
        {
            return InvokeHttpGetFunction(() => _service.GetWorkflowState(requisitionId));
        }

        private int CurrentUserId
        {
            get
            {
                RbacUser user = HttpContext.Session.Get<RbacUser>("currentuser");
                return user == null ? 0 : user.EmployeeId;
            }
        }

        private string CurrentUserName
        {
            get
            {
                RbacUser user = HttpContext.Session.Get<RbacUser>("currentuser");
                return user == null ? null : user.UserName;
            }
        }
    }
}
