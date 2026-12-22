using System;
using System.Collections.Generic;
using System.Globalization;
using DanpheEMR.Contracts.Radiology;
using DanpheEMR.RadiologyIntegration;
using Microsoft.AspNetCore.Mvc;
using Serilog;

namespace DanpheEMR.Controllers.RadiologyIntegration
{
    /// <summary>
    /// The study list: what a radiologist searches before there is a study to open.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Phase 3 needed this to exist. The viewer page can open one study, but a deep link is not a
    /// workflow — without a list, the only way into the new viewer is for someone to paste a DICOM UID,
    /// which means in practice nobody gets there. This screen is the missing half.
    /// </para>
    /// <para>
    /// <b>Additive, like the rest of the phase.</b> It is a new route beside the legacy radiology
    /// screens; no legacy view, controller or route is altered, and the legacy viewer address stays in
    /// <c>Dicom.dicomViewerUrl</c>. A study whose pixels live in the legacy blob store is listed and
    /// labelled, but not linked into the DICOMweb viewer, because that viewer cannot read it — offering
    /// the link would be offering a 502.
    /// </para>
    /// <para>
    /// Reads are gated by <c>Radiology.Integration.StudyIndexRead</c> inside the service, so with the
    /// shipped defaults the page renders with a "switched off" notice instead of failing.
    /// </para>
    /// </remarks>
    [Route("radiology/studies")]
    public class RadiologyStudyListController : Controller
    {
        private readonly IRadiologyIntegrationService _service;
        private readonly Microsoft.Extensions.Configuration.IConfiguration _configuration;

        /// <summary>Creates the controller.</summary>
        /// <param name="service">Integration service; the study index read lives there.</param>
        /// <param name="configuration">Configuration, for the legacy viewer URL shape.</param>
        public RadiologyStudyListController(
            IRadiologyIntegrationService service,
            Microsoft.Extensions.Configuration.IConfiguration configuration)
        {
            _service = service ?? throw new ArgumentNullException(nameof(service));
            _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        }

        /// <summary>
        /// Renders the study list for the supplied filters. No filters means the most recent studies.
        /// </summary>
        /// <param name="patientId">Exact hospital patient code.</param>
        /// <param name="accession">Exact accession number.</param>
        /// <param name="modality">Exact DICOM modality code.</param>
        /// <param name="from">First local date, <c>yyyy-MM-dd</c>.</param>
        /// <param name="to">Last local date, <c>yyyy-MM-dd</c>, inclusive.</param>
        public IActionResult Index(
            [FromQuery] string patientId = null,
            [FromQuery] string accession = null,
            [FromQuery] string modality = null,
            [FromQuery] string from = null,
            [FromQuery] string to = null)
        {
            StudyListView model = new StudyListView
            {
                PatientId = (patientId ?? string.Empty).Trim(),
                Accession = (accession ?? string.Empty).Trim(),
                Modality = (modality ?? string.Empty).Trim(),
                From = (from ?? string.Empty).Trim(),
                To = (to ?? string.Empty).Trim(),
                Items = new List<StudyIndexDto>(),
                // Empty when the hospital has not described its legacy viewer's URL shape: the row then keeps
                // its label instead of offering a link that cannot resolve.
                LegacyTemplate = _configuration["RadiologyViewer:LegacyViewerUrlTemplate"] ?? string.Empty
            };

            // Dates arrive as text so a typo is a message naming the field, not a silent default of
            // 0001-01-01 that returns an empty list and looks like "no studies".
            DateTime? fromDate;
            DateTime? toDate;

            if (!TryParseLocalDate(model.From, out fromDate) || !TryParseLocalDate(model.To, out toDate))
            {
                model.ListError = "Dates must be written as yyyy-MM-dd (for example 2026-12-21).";
                return View(model);
            }

            if (fromDate.HasValue && toDate.HasValue && fromDate.Value > toDate.Value)
            {
                model.ListError = "'From' is later than 'To', so the window is empty.";
                return View(model);
            }

            try
            {
                StudySearchResultDto result = _service.SearchStudies(new StudySearchQueryDto
                {
                    PatientId = model.PatientId,
                    AccessionNumber = model.Accession,
                    Modality = model.Modality,
                    FromDate = fromDate,
                    ToDate = toDate
                });

                model.Items = result.Items ?? new List<StudyIndexDto>();
                model.Truncated = result.Truncated;
                model.Take = result.Take;
            }
            catch (RadiologyIntegrationDisabledException ex)
            {
                // A switched-off gate is a configuration state, so say which flag rather than an error.
                model.ListError = "The integration study index is switched off on this server (" + ex.FlagKey + ").";
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Study list could not be read.");
                model.ListError = ex.Message;
            }

            return View(model);
        }

        /// <summary>
        /// Parses a <c>yyyy-MM-dd</c> value as a hospital-local calendar date.
        /// </summary>
        /// <param name="value">Raw value; empty means "not supplied".</param>
        /// <param name="parsed">The date when this returns true.</param>
        private static bool TryParseLocalDate(string value, out DateTime? parsed)
        {
            parsed = null;

            if (string.IsNullOrWhiteSpace(value))
            {
                return true;
            }

            if (DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime date))
            {
                parsed = date.Date;
                return true;
            }

            return false;
        }
    }

    /// <summary>Everything the study list view renders. Plain data: no logic lives here.</summary>
    public class StudyListView
    {
        /// <summary>Patient code as typed, echoed back into the form.</summary>
        public string PatientId { get; set; }

        /// <summary>Accession as typed, echoed back into the form.</summary>
        public string Accession { get; set; }

        /// <summary>Modality as typed, echoed back into the form.</summary>
        public string Modality { get; set; }

        /// <summary>First date as typed, echoed back into the form.</summary>
        public string From { get; set; }

        /// <summary>Last date as typed, echoed back into the form.</summary>
        public string To { get; set; }

        /// <summary>Rows for this page, newest study first.</summary>
        public IList<StudyIndexDto> Items { get; set; }

        /// <summary>True when more studies match than were returned.</summary>
        public bool Truncated { get; set; }

        /// <summary>Page size the service applied.</summary>
        public int Take { get; set; }

        /// <summary>Why the list is empty or refused, when that is known. Empty on a normal read.</summary>
        public string ListError { get; set; }

        /// <summary>
        /// Configured legacy-viewer URL shape, with <c>{studyInstanceUid}</c> / <c>{accession}</c> placeholders.
        /// Empty means no legacy links are offered.
        /// </summary>
        public string LegacyTemplate { get; set; }
    }
}
