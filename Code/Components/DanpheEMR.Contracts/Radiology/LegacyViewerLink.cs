using System;
using System.Text.RegularExpressions;

namespace DanpheEMR.Contracts.Radiology
{
    /// <summary>
    /// Builds a link into the legacy Cornerstone viewer from a configured template.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The legacy viewer is a deployed SPA whose URL shape is the hospital's, not ours: this repository
    /// reads it from <c>Dicom.dicomViewerUrl</c> and builds query strings in the browser, so there is no
    /// server-side contract to copy. Guessing "<c>?studyInstanceUID=</c>" would produce a link that looks
    /// right and opens the wrong study or nothing at all — so the shape is configuration, and when no
    /// template is configured the pages keep the honest label instead of a link that cannot work.
    /// </para>
    /// <para>
    /// Three refusals, each for a reason: a blank template, a template containing neither placeholder
    /// (it could not identify a study), and a result that is not an http(s) absolute URL. Every refusal
    /// returns <c>null</c>, which the caller renders as "no link".
    /// </para>
    /// </remarks>
    public static class LegacyViewerLink
    {
        /// <summary>Placeholder replaced with the URL-encoded Study Instance UID.</summary>
        public const string StudyPlaceholder = "{studyInstanceUid}";

        /// <summary>Placeholder replaced with the URL-encoded accession number.</summary>
        public const string AccessionPlaceholder = "{accession}";

        /// <summary>
        /// Substitutes a study's identifiers into the configured template.
        /// </summary>
        /// <param name="template">
        /// e.g. <c>http://legacy-host/DanpheApp/#/radiology/viewer?study={studyInstanceUid}</c>.
        /// </param>
        /// <param name="studyInstanceUid">Study to open; may be empty, in which case its placeholder is left as-is.</param>
        /// <param name="accessionNumber">Accession number; may be empty.</param>
        /// <returns>The link, or <c>null</c> when no usable link can be built.</returns>
        public static string Build(string template, string studyInstanceUid, string accessionNumber)
        {
            if (string.IsNullOrWhiteSpace(template))
            {
                return null;
            }

            bool namesStudy = template.IndexOf(StudyPlaceholder, StringComparison.OrdinalIgnoreCase) >= 0;
            bool namesAccession = template.IndexOf(AccessionPlaceholder, StringComparison.OrdinalIgnoreCase) >= 0;

            if (!namesStudy && !namesAccession)
            {
                return null;
            }

            string link = template.Trim();

            if (namesStudy && !string.IsNullOrWhiteSpace(studyInstanceUid))
            {
                link = Replace(link, StudyPlaceholder, Uri.EscapeDataString(studyInstanceUid.Trim()));
            }

            if (namesAccession && !string.IsNullOrWhiteSpace(accessionNumber))
            {
                link = Replace(link, AccessionPlaceholder, Uri.EscapeDataString(accessionNumber.Trim()));
            }

            // A template that still carries an unfilled placeholder would send the browser somewhere the
            // viewer cannot resolve; better no link than a broken one.
            if (link.IndexOf(StudyPlaceholder, StringComparison.OrdinalIgnoreCase) >= 0
                || link.IndexOf(AccessionPlaceholder, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return null;
            }

            if (!Uri.TryCreate(link, UriKind.Absolute, out Uri parsed)
                || (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps))
            {
                return null;
            }

            return link;
        }

        private static string Replace(string template, string placeholder, string value)
        {
            return Regex.Replace(template, Regex.Escape(placeholder), _ => value, RegexOptions.IgnoreCase);
        }
    }
}
