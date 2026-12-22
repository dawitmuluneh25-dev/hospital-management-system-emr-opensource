using System;
using System.Collections.Generic;

namespace DanpheEMR.Contracts.Radiology
{
    /// <summary>
    /// What a person at a workstation is looking for in the study index, for the study list screen.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is the <em>human</em> read path and it is deliberately narrower than the reconciliation
    /// cursor (<c>ListStudies</c>): every field is an exact value a caller typed or scanned, and the
    /// window is bounded. A screen that could ask for "everything, newest first" without a limit is a
    /// screen that pulls a hospital's whole imaging history into one response.
    /// </para>
    /// <para>
    /// An empty query is legal and means "the most recent studies", because the first thing a
    /// radiologist wants is today's worklist, not an error message asking them to fill a form.
    /// </para>
    /// </remarks>
    public class StudySearchQueryDto
    {
        /// <summary>Exact hospital patient code (<c>PAT_Patient.PatientCode</c>), when the caller knows it.</summary>
        public string PatientId { get; set; }

        /// <summary>Exact accession number, <c>RAD-{id:D8}</c> or whatever numbering the RIS owns.</summary>
        public string AccessionNumber { get; set; }

        /// <summary>Exact DICOM modality code (0008,0060), e.g. <c>CT</c>. Compared case-insensitively.</summary>
        public string Modality { get; set; }

        /// <summary>
        /// First hospital-local calendar date, inclusive. Compared against <c>StudyDate</c> exactly as
        /// the modality sent it — no zone conversion, because shifting a study across midnight would
        /// move it out of the day the technologist ran it.
        /// </summary>
        public DateTime? FromDate { get; set; }

        /// <summary>Last hospital-local calendar date, inclusive.</summary>
        public DateTime? ToDate { get; set; }

        /// <summary>Maximum rows; clamped to 1..<see cref="StudySearchLimits.MaxTake"/>. 0 means the default.</summary>
        public int Take { get; set; }
    }

    /// <summary>Result of a study-index search: one page, and whether more rows match than were returned.</summary>
    /// <remarks>
    /// <see cref="Truncated"/> exists so the screen can say "more studies match; narrow the search"
    /// instead of presenting a page as if it were the whole answer. A silent cap on a clinical list is
    /// how a study goes unseen and gets reported as missing.
    /// </remarks>
    public class StudySearchResultDto
    {
        /// <summary>Rows for this page, newest study first.</summary>
        public IList<StudyIndexDto> Items { get; set; }

        /// <summary>True when more rows match than this page holds.</summary>
        public bool Truncated { get; set; }

        /// <summary>Page size the service applied after clamping, so the screen can echo it.</summary>
        public int Take { get; set; }
    }

    /// <summary>Bounds of the study-list query, kept in one place so screen and service cannot disagree.</summary>
    public static class StudySearchLimits
    {
        /// <summary>Page size when the caller asks for none. A screenful, not a dump.</summary>
        public const int DefaultTake = 50;

        /// <summary>Largest page the service will return, whatever the caller asks for.</summary>
        public const int MaxTake = 200;
    }
}
