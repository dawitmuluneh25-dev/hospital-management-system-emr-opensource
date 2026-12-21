using System;
using System.Collections.Generic;

namespace DanpheEMR.Contracts.Radiology
{
    /// <summary>
    /// A modality worklist query: what a scanner (or a workstation acting for one) asked for.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Dates are <b>hospital-local calendar dates</b>, not UTC. A worklist is a schedule — "what is
    /// booked in room 3 on Tuesday" — and <c>RAD_PatientImagingRequisition.ImagingDate</c> is stored
    /// local. Converting a schedule to UTC and back would move exams across midnight for a hospital
    /// whose offset is not zero, which is how a patient ends up on the wrong day's list.
    /// </para>
    /// <para>
    /// Every filter is optional. The EMR bounds the window itself: an unbounded query against a
    /// requisition table is a table scan on the clinical database, so a caller that asks for a year
    /// is refused rather than served slowly.
    /// </para>
    /// </remarks>
    public class WorklistQueryDto
    {
        /// <summary>DICOM modality code the caller wants (<c>CT</c>, <c>MR</c>, <c>US</c>, <c>CR</c>…). Null means any.</summary>
        public string Modality { get; set; }

        /// <summary>First scheduled date to include (local, midnight). Null means "today" as decided by the EMR.</summary>
        public DateTime? FromDate { get; set; }

        /// <summary>Last scheduled date to include (local, inclusive). Null means the EMR's default look-ahead.</summary>
        public DateTime? ToDate { get; set; }

        /// <summary>Exact accession (<c>RAD-{id:D8}</c>) when the caller is looking for one known order.</summary>
        public string AccessionNumber { get; set; }

        /// <summary>Exact patient code when the caller wants one patient's booked exams.</summary>
        public string PatientId { get; set; }

        /// <summary>Maximum items to return; the EMR clamps this to 1..500.</summary>
        public int Take { get; set; } = 100;
    }

    /// <summary>
    /// One scheduled procedure step, as a modality needs it.
    /// </summary>
    /// <remarks>
    /// Field names follow the DICOM worklist information model rather than the EMR's column names, so
    /// the gateway maps names to tags in one place and the EMR never has to know what (0040,0002) is.
    /// <see cref="Modality"/> is derived from the EMR's imaging-type name, which is free text; the raw
    /// name is carried alongside so a site can override the mapping without a code change.
    /// </remarks>
    public class WorklistItemDto
    {
        /// <summary>Order this step belongs to.</summary>
        public int ImagingRequisitionId { get; set; }

        /// <summary><c>RAD-{ImagingRequisitionId:D8}</c> — the correlation key every interface agrees on.</summary>
        public string AccessionNumber { get; set; }

        /// <summary>Scheduled procedure step id: one step per order today, so it is derived from the accession.</summary>
        public string ScheduledProcedureStepId { get; set; }

        /// <summary>Hospital patient code (the DICOM PatientID).</summary>
        public string PatientId { get; set; }

        /// <summary>Name in DICOM order: <c>Family^Given^Middle</c>. Empty when the patient row is missing.</summary>
        public string PatientName { get; set; }

        /// <summary><c>yyyyMMdd</c>, or null when the patient's date of birth is unknown to the EMR.</summary>
        public string BirthDate { get; set; }

        /// <summary>DICOM sex: <c>M</c>, <c>F</c> or <c>O</c>. Null when it cannot be mapped.</summary>
        public string Sex { get; set; }

        /// <summary>Derived DICOM modality code. Null when the EMR's type name maps to nothing.</summary>
        public string Modality { get; set; }

        /// <summary>The EMR imaging-type name the modality was derived from (<c>X-ray</c>, <c>USG</c>…).</summary>
        public string ImagingTypeName { get; set; }

        /// <summary>Scheduled start, hospital-local.</summary>
        public DateTime ScheduledStart { get; set; }

        /// <summary>Requested procedure description — the imaging item the clinician ordered.</summary>
        public string RequestedProcedureDescription { get; set; }

        /// <summary>Requested procedure id; the accession, so a modality can correlate its images.</summary>
        public string RequestedProcedureId { get; set; }

        /// <summary>Procedure code from the EMR item master, when one is recorded.</summary>
        public string ProcedureCode { get; set; }

        /// <summary>Referring clinician, in DICOM order when the name can be split.</summary>
        public string ReferringPhysicianName { get; set; }

        /// <summary>DICOM requested-procedure priority: <c>STAT</c>, <c>HIGH</c> or <c>ROUTINE</c>.</summary>
        public string Priority { get; set; }

        /// <summary>Ward or department the patient is in, when the order records one.</summary>
        public string Location { get; set; }

        /// <summary>Visit id, so a modality can print it on the worklist ticket.</summary>
        public string AdmissionId { get; set; }
    }

    /// <summary>What the EMR returned for a worklist query, including what it could not answer.</summary>
    public class WorklistResultDto
    {
        /// <summary>The scheduled steps, oldest first.</summary>
        public IList<WorklistItemDto> Items { get; set; } = new List<WorklistItemDto>();

        /// <summary>
        /// True when the EMR stopped reading before it ran out of matching orders. Reported rather than
        /// swallowed: a truncated worklist tells a technologist they have three patients when they have
        /// thirty.
        /// </summary>
        public bool Truncated { get; set; }

        /// <summary>
        /// Orders in the window whose imaging type maps to no modality. They are excluded from the
        /// answer — a response with no (0008,0060) is one a modality cannot match — and counted here so
        /// the omission is visible on the gateway's health rather than looking like an empty schedule.
        /// </summary>
        public int UnmappedModalityCount { get; set; }

        /// <summary>Window actually applied, after defaults. Local dates.</summary>
        public DateTime AppliedFromDate { get; set; }

        /// <summary>End of the window actually applied. Local date.</summary>
        public DateTime AppliedToDate { get; set; }
    }
}
