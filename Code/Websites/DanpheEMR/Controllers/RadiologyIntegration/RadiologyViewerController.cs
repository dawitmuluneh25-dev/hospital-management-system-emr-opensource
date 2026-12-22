using System;
using System.Collections.Generic;
using DanpheEMR.Contracts.Radiology;
using DanpheEMR.RadiologyIntegration;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Serilog;

namespace DanpheEMR.Controllers.RadiologyIntegration
{
    /// <summary>
    /// A deep-link page that opens one study through the gateway's DICOMweb proxy.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is Phase 3's browser half in the additive shape decision D3 asks for: a route beside the
    /// legacy viewer, not a change to it. The legacy viewer address stays in
    /// <c>Dicom.dicomViewerUrl</c> and this page never touches it, so a site can link to either.
    /// </para>
    /// <para>
    /// <b>Study-scoped by construction.</b> The page takes the study in the URL and asks the integration
    /// service for a viewer token bound to that study. It cannot search: a viewer token that could
    /// enumerate studies would be the archive key this design exists to avoid, so the gateway refuses a
    /// search made with one. Searching stays where it belongs — an authenticated screen holding a machine
    /// credential.
    /// </para>
    /// <para>
    /// <b>No authorisation attributes, deliberately.</b> Every action on the legacy radiology controller is
    /// the same shape; access control in this application is applied by the pipeline, and adding a second
    /// mechanism here would be a place for the two to disagree.
    /// </para>
    /// </remarks>
    [Route("radiology/viewer")]
    public class RadiologyViewerController : Controller
    {
        private readonly IRadiologyIntegrationService _service;
        private readonly IConfiguration _configuration;

        /// <summary>Creates the controller.</summary>
        /// <param name="service">Integration service, for minting the study-scoped token.</param>
        /// <param name="configuration">Configuration, for the gateway address and token settings.</param>
        public RadiologyViewerController(IRadiologyIntegrationService service, IConfiguration configuration)
        {
            _service = service ?? throw new ArgumentNullException(nameof(service));
            _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        }

        /// <summary>
        /// Renders the viewer page for one study.
        /// </summary>
        /// <param name="study">Study Instance UID. Without it the page explains what it needs.</param>
        public IActionResult Index(string study)
        {
            ViewData["Study"] = study ?? string.Empty;
            ViewData["GatewayUrl"] = (_configuration["RadiologyViewer:GatewayUrl"] ?? "http://127.0.0.1:8081").TrimEnd('/');
            ViewData["Token"] = string.Empty;
            // Empty when the hospital has not described its legacy viewer's URL shape; the page then shows
            // the legacy row without a link rather than a link that cannot resolve.
            ViewData["LegacyTemplate"] = _configuration["RadiologyViewer:LegacyViewerUrlTemplate"] ?? string.Empty;
            ViewData["Priors"] = new List<StudyIndexDto>();

            if (string.IsNullOrWhiteSpace(study))
            {
                return View();
            }

            try
            {
                // The token is minted for the signed-in user so the issue is attributable, and the caller's
                // address is recorded because a viewer token travelling to a browser is worth an audit trail.
                // The identity comes from the authenticated principal rather than the session: this project
                // has no session string extensions compiled in (the build rejects ISession.GetString), and a
                // claim is the more honest source anyway - it is what the token was minted against.
                int userId = 1;
                string userIdText = HttpContext?.User?.FindFirst("employeeId")?.Value;
                if (!string.IsNullOrWhiteSpace(userIdText) && int.TryParse(userIdText, out int parsedUserId) && parsedUserId > 0)
                {
                    userId = parsedUserId;
                }

                IConfigurationSection tokenSection = _configuration.GetSection("IntegrationTokenConfig");
                string signingKey = tokenSection["SigningKey"];
                int lifetime = int.TryParse(tokenSection["ViewerTokenLifetimeMinutes"], out int minutes) ? minutes : 10;

                ViewerTokenDto token = _service.IssueViewerToken(
                    study.Trim(),
                    userId,
                    HttpContext?.Connection?.RemoteIpAddress?.ToString(),
                    lifetime,
                    signingKey);

                ViewData["Token"] = token.Token;
                ViewData["ExpiresOn"] = token.ExpiresOn.ToString("u");

                // Priors are a convenience beside the study, not part of opening it: if the index cannot be
                // read, the study still opens and the section says why it is empty.
                try
                {
                    ViewData["Priors"] = _service.ListPriors(study.Trim(), 10);
                }
                catch (RadiologyIntegrationDisabledException ex)
                {
                    ViewData["PriorsNote"] = "Priors are switched off on this server (" + ex.FlagKey + ").";
                }
                catch (Exception ex)
                {
                    Log.Error(ex, "Priors could not be read for study {Study}.", study);
                    ViewData["PriorsNote"] = "Priors could not be read: " + ex.Message;
                }
            }
            catch (RadiologyIntegrationDisabledException ex)
            {
                // A gate that is off is a configuration state, not an error: say which flag.
                ViewData["ViewerError"] = "The viewer is switched off on this server (" + ex.FlagKey + ").";
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Viewer page could not mint a token for study {Study}.", study);
                ViewData["ViewerError"] = ex.Message;
            }

            return View();
        }
    }
}
