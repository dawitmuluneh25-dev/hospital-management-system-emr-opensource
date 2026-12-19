using DanpheEMR.Contracts.Radiology;
using FellowOakDicom;

namespace Danphe.RadiologyGateway.Dicom;

/// <summary>
/// One received instance, reduced to the facts the gateway needs: identity, where it was staged and
/// the registration payload for the EMR.
/// </summary>
public sealed class MappedInstance
{
    /// <summary>DICOM (0020,000D). Empty when the modality sent none, which is a protocol error.</summary>
    public string StudyInstanceUid { get; init; } = string.Empty;

    /// <summary>DICOM (0020,000E).</summary>
    public string SeriesInstanceUid { get; init; } = string.Empty;

    /// <summary>DICOM (0008,0018).</summary>
    public string SopInstanceUid { get; init; } = string.Empty;

    /// <summary>DICOM (0008,0016).</summary>
    public string SopClassUid { get; init; } = string.Empty;

    /// <summary>True when the study UID is syntactically usable as the index key.</summary>
    public bool IsPlausibleStudyUid { get; init; }

    /// <summary>Registration payload derived from the dataset; pixels are never included.</summary>
    public StudyRegistrationDto Registration { get; init; } = new();
}

/// <summary>
/// Maps a received <see cref="DicomDataset"/> onto the EMR registration contract.
/// </summary>
/// <remarks>
/// Deliberately a pure function over the dataset: no network, no filesystem, so the mapping rules
/// can be tested without a PACS, a listener or a database. The mapping itself is the one in
/// <c>references/data-mappings.md</c> — patient identity is <c>PatientID</c> plus an issuer, and the
/// accession is passed through verbatim because a RIS may own numbering (decision D1).
/// </remarks>
public static class StudyDatasetMapper
{
    /// <summary>Maps one instance dataset; returns null when the study UID is unusable.</summary>
    /// <param name="dataset">Dataset as received in a C-STORE.</param>
    /// <param name="sourceAeTitle">Calling AE title, recorded for the AE-title audit trail.</param>
    /// <param name="patientIdIssuer">
    /// Issuer to assert for the patient id. Empty means "unknown", which sends the study to the
    /// unmatched queue rather than guessing (plan §7.3: never fuzzy-match).
    /// </param>
    public static MappedInstance? Map(DicomDataset dataset, string? sourceAeTitle, string? patientIdIssuer)
    {
        ArgumentNullException.ThrowIfNull(dataset);

        string studyUid = Value(dataset, DicomTag.StudyInstanceUID);
        if (string.IsNullOrWhiteSpace(studyUid))
        {
            // No study UID means the object cannot be indexed or correlated; reject rather than
            // invent one, because a fabricated UID would be indistinguishable from a real study.
            return null;
        }

        string patientId = Value(dataset, DicomTag.PatientID);
        string accession = Value(dataset, DicomTag.AccessionNumber);

        return new MappedInstance
        {
            StudyInstanceUid = studyUid,
            SeriesInstanceUid = Value(dataset, DicomTag.SeriesInstanceUID),
            SopInstanceUid = Value(dataset, DicomTag.SOPInstanceUID),
            SopClassUid = Value(dataset, DicomTag.SOPClassUID),
            IsPlausibleStudyUid = RadiologyConstants.IsPlausibleStudyInstanceUid(studyUid),
            Registration = new StudyRegistrationDto
            {
                StudyInstanceUID = studyUid,
                AccessionNumber = accession,
                PatientId = patientId,
                // An issuer is required whenever a patient id is present; without one the EMR
                // cannot resolve the patient and queues the study instead of half-claiming it.
                PatientIdIssuer = string.IsNullOrWhiteSpace(patientId) ? string.Empty : (patientIdIssuer ?? string.Empty),
                PatientName = Value(dataset, DicomTag.PatientName),
                Modality = Value(dataset, DicomTag.Modality),
                StudyDate = StudyDate(dataset),
                StudyDescription = Value(dataset, DicomTag.StudyDescription),
                SeriesCount = 1,
                InstanceCount = 1,
                StorageBackend = RadiologyConstants.StorageBackendPacs,
                SourceAeTitle = sourceAeTitle ?? string.Empty,
                CorrelationId = Guid.NewGuid().ToString("N")
            }
        };
    }

    private static string Value(DicomDataset dataset, DicomTag tag)
    {
        if (!dataset.Contains(tag))
        {
            return string.Empty;
        }

        // GetSingleValueOrDefault<string> applies fo-dicom's element conversion, so AE/DA/PN/LO all
        // arrive as their display string instead of throwing on a type mismatch.
        return dataset.GetSingleValueOrDefault(tag, string.Empty) ?? string.Empty;
    }

    private static DateTime? StudyDate(DicomDataset dataset)
    {
        if (!dataset.TryGetSingleValue(DicomTag.StudyDate, out DateTime studyDate))
        {
            return null;
        }

        return studyDate == DateTime.MinValue ? null : studyDate;
    }
}
