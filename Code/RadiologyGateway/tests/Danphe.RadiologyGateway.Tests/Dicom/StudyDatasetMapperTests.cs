using Danphe.RadiologyGateway.Dicom;
using DanpheEMR.Contracts.Radiology;
using FellowOakDicom;
using Xunit;

namespace Danphe.RadiologyGateway.Tests.Dicom;

/// <summary>
/// Mapping rules for a received instance. These run without a PACS, a listener or a database: the
/// mapper is the part of the inbound path whose mistakes are silent, so it is tested directly.
/// </summary>
public sealed class StudyDatasetMapperTests
{
    private const string StudyUid = "1.2.826.0.1.3680043.10.99.1";

    [Fact]
    public void Map_CopiesTheFieldsTheIndexNeeds()
    {
        DicomDataset dataset = SyntheticInstance.Build();

        MappedInstance? mapped = StudyDatasetMapper.Map(dataset, "CT_SCU", "HOSP01");

        Assert.NotNull(mapped);
        Assert.True(mapped!.IsPlausibleStudyUid);
        Assert.Equal(StudyUid, mapped.StudyInstanceUid);
        Assert.Equal("HOSP01", mapped.Registration.PatientIdIssuer);
        Assert.Equal("PAT-000123", mapped.Registration.PatientId);
        Assert.Equal("RAD-00000042", mapped.Registration.AccessionNumber);
        Assert.Equal("SHARMA^RAM", mapped.Registration.PatientName);
        Assert.Equal("CT", mapped.Registration.Modality);
        Assert.Equal("CT ABDOMEN PLAIN", mapped.Registration.StudyDescription);
        Assert.Equal(new DateTime(2026, 12, 19), mapped.Registration.StudyDate);
        Assert.Equal("CT_SCU", mapped.Registration.SourceAeTitle);
        Assert.Equal("PACS", mapped.Registration.StorageBackend);
    }

    [Fact]
    public void Map_RejectsAnInstanceWithoutAStudyUid()
    {
        var dataset = new DicomDataset
        {
            { DicomTag.SOPClassUID, DicomUID.CTImageStorage },
            { DicomTag.SOPInstanceUID, "1.2.3.4.5" },
            { DicomTag.PatientID, "PAT-1" }
        };

        // A fabricated study UID would be indistinguishable from a real study; reject instead.
        Assert.Null(StudyDatasetMapper.Map(dataset, "CT_SCU", "HOSP01"));
    }

    [Fact]
    public void Map_LeavesTheIssuerEmptyWhenNoPatientIdWasSent()
    {
        DicomDataset dataset = SyntheticInstance.Build(patientId: string.Empty);

        MappedInstance? mapped = StudyDatasetMapper.Map(dataset, "CT_SCU", "HOSP01");

        Assert.NotNull(mapped);
        // An issuer without a patient id would assert an identity the modality never claimed.
        Assert.Equal(string.Empty, mapped!.Registration.PatientIdIssuer);
    }

    [Fact]
    public void Map_KeepsAnAccessionVerbatimBecauseARisMayOwnNumbering()
    {
        DicomDataset dataset = SyntheticInstance.Build(accession: "RIS/2026/00042");

        MappedInstance? mapped = StudyDatasetMapper.Map(dataset, "CT_SCU", "HOSP01");

        Assert.Equal("RIS/2026/00042", mapped!.Registration.AccessionNumber);
    }

    [Fact]
    public void Map_FlagsAPlausibleUidAsUsable()
    {
        DicomDataset dataset = SyntheticInstance.Build(studyUid: "1.2.840.113619.2.55.3");

        MappedInstance? mapped = StudyDatasetMapper.Map(dataset, "CT_SCU", "HOSP01");

        Assert.NotNull(mapped);
        Assert.True(mapped!.IsPlausibleStudyUid);
    }

    [Fact]
    public void TheUidCheckRejectsWhatTheStandardWould()
    {
        // fo-dicom refuses to build a dataset with a malformed UI, so the guard is exercised
        // directly: it is the last line of defence for a UID that arrives through another path.
        Assert.False(RadiologyConstants.IsPlausibleStudyInstanceUid("not-a-uid"));
        Assert.False(RadiologyConstants.IsPlausibleStudyInstanceUid(string.Empty));
        Assert.True(RadiologyConstants.IsPlausibleStudyInstanceUid("1.2.840.113619.2.55.3"));
    }
}

/// <summary>Builds a small but realistic instance dataset (no pixel data).</summary>
internal static class SyntheticInstance
{
    internal const string StudyInstanceUid = "1.2.826.0.1.3680043.10.99.1";
    internal const string SeriesInstanceUid = "1.2.826.0.1.3680043.10.99.1.1";
    internal const string SopInstanceUid = "1.2.826.0.1.3680043.10.99.1.1.1";

    internal static DicomDataset Build(
        string studyUid = StudyInstanceUid,
        string patientId = "PAT-000123",
        string accession = "RAD-00000042")
    {
        return new DicomDataset
        {
            { DicomTag.SOPClassUID, DicomUID.CTImageStorage },
            { DicomTag.SOPInstanceUID, SopInstanceUid },
            { DicomTag.StudyInstanceUID, studyUid },
            { DicomTag.SeriesInstanceUID, SeriesInstanceUid },
            { DicomTag.PatientID, patientId },
            { DicomTag.PatientName, "SHARMA^RAM" },
            { DicomTag.AccessionNumber, accession },
            { DicomTag.Modality, "CT" },
            { DicomTag.StudyDate, new DateTime(2026, 12, 19) },
            { DicomTag.StudyDescription, "CT ABDOMEN PLAIN" },
            { DicomTag.Rows, (ushort)2 },
            { DicomTag.Columns, (ushort)2 },
            { DicomTag.BitsAllocated, (ushort)16 },
            { DicomTag.BitsStored, (ushort)12 },
            { DicomTag.HighBit, (ushort)11 },
            { DicomTag.PixelRepresentation, (ushort)0 },
            { DicomTag.SamplesPerPixel, (ushort)1 },
            { DicomTag.PhotometricInterpretation, "MONOCHROME2" },
            // PixelData is VR OB, so the buffer must be bytes; the mapper never looks at it, but a
            // dataset without it is not what a modality sends.
            { DicomTag.PixelData, new byte[] { 0, 1, 0, 2, 0, 3, 0, 4 } }
        };
    }
}
