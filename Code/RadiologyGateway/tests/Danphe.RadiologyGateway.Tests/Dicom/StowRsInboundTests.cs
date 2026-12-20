using System.Text;
using Danphe.RadiologyGateway.Configuration;
using Danphe.RadiologyGateway.Dicom;
using FellowOakDicom;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Danphe.RadiologyGateway.Tests.Dicom;

/// <summary>
/// Inbound STOW-RS: the path a DICOMweb-only sender uses when it has no DIMSE route into the gateway.
/// The tests concentrate on the answers that are easy to get wrong — a body with no boundary, a part
/// that is not DICOM, a dataset with no study UID, and the difference between "stored" and "partial".
/// </summary>
public sealed class StowRsInboundTests : IDisposable
{
    private const string StudyUid = "1.2.826.0.1.3680043.10.9991.1";
    private const string SopInstanceUid = "1.2.826.0.1.3680043.10.9991.1.1";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "stow-in-" + Guid.NewGuid().ToString("N"));

    public StowRsInboundTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public async Task AMultipartBodyWithoutABoundary_IsRefused()
    {
        DefaultHttpContext context = new DefaultHttpContext();
        context.Request.ContentType = "multipart/related";
        context.Request.Body = new MemoryStream(new byte[] { 1, 2, 3 });

        (IReadOnlyList<StowRsPart>? parts, string? error) =
            await StowRsMultipart.ReadAsync(context.Request, WebOptions(), CancellationToken.None);

        Assert.Null(parts);
        Assert.Contains("boundary", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ABareApplicationDicomBody_IsNotAStoreRequest()
    {
        // PS3.18 F.2 requires multipart/related. Accepting a single part would mean accepting a
        // different transaction and calling it the same thing.
        DefaultHttpContext context = new DefaultHttpContext();
        context.Request.ContentType = "application/dicom";
        context.Request.Body = new MemoryStream(new byte[] { 1, 2, 3 });

        (IReadOnlyList<StowRsPart>? parts, string? error) =
            await StowRsMultipart.ReadAsync(context.Request, WebOptions(), CancellationToken.None);

        Assert.Null(parts);
        Assert.Contains("multipart/related", error);
    }

    [Fact]
    public async Task OneInstance_IsStaged_AndEchoedBack()
    {
        byte[] body = Multipart("boundary-1", Serialize(Instance(StudyUid, SopInstanceUid)));
        (IReadOnlyList<StowRsPart>? parts, string? error) = await ReadAsync(body, "boundary-1");

        Assert.NotNull(parts);
        Assert.Null(error);
        Assert.Single(parts!);

        StowRsReceiver receiver = Receiver();
        StowRsOutcome outcome = await receiver.ReceiveAsync(parts!, CancellationToken.None);

        Assert.True(outcome.AnyStored);
        Assert.False(outcome.AnyRejected);
        Assert.Equal(200, outcome.StatusCode);

        // The object is on disk, in the same layout the DIMSE listener produces, with the sidecar the
        // registration retry loop reads. Path shape is the inbox's business; existence is the contract.
        string[] staged = Directory.GetFiles(_root, SopInstanceUid + ".dcm", SearchOption.AllDirectories);
        Assert.Single(staged);
        Assert.True(File.Exists(staged[0] + ".pending.json"), "registration sidecar must be written with the instance");

        string xml = StowRsResponse.Write(outcome);
        Assert.Contains("ReferencedSOPSequence", xml);
        Assert.DoesNotContain("FailedSOPSequence", xml);
        Assert.Contains(SopInstanceUid, xml);
    }

    [Fact]
    public async Task ADatasetWithoutAStudyUid_IsRefused()
    {
        DicomDataset dataset = Dataset("1.2.826.0.1.3680043.10.9991.9.1");
        dataset.AddOrUpdate(DicomTag.StudyInstanceUID, string.Empty);

        StowRsOutcome outcome = await Receiver().ReceiveAsync(PartsOf(Serialize(new DicomFile(dataset))), CancellationToken.None);

        Assert.False(outcome.AnyStored);
        Assert.True(outcome.AnyRejected);
        // Nothing stored: a 409, not a 202. "Partial success" must mean a partial write happened.
        Assert.Equal(409, outcome.StatusCode);
        Assert.Contains("StudyInstanceUID", outcome.Rejected[0].Reason);

        string xml = StowRsResponse.Write(outcome);
        Assert.Contains("FailedSOPSequence", xml);
        Assert.DoesNotContain("ReferencedSOPSequence", xml);
        Assert.Empty(Directory.GetFiles(_root, "*.dcm", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task BytesThatAreNotDicom_AreRefused()
    {
        StowRsOutcome outcome = await Receiver().ReceiveAsync(PartsOf(new byte[] { 0x00, 0x11, 0x22, 0x33 }), CancellationToken.None);

        Assert.True(outcome.AnyRejected);
        Assert.Equal(409, outcome.StatusCode);
        Assert.Contains("Part 10", outcome.Rejected[0].Reason);
    }

    [Fact]
    public async Task AGoodInstanceAndABadOne_ArePartial_AndReportedAs202()
    {
        StowRsReceiver receiver = Receiver();
        List<StowRsPart> parts = new List<StowRsPart>();
        parts.AddRange(PartsOf(Serialize(Instance(StudyUid, SopInstanceUid))));
        parts.AddRange(PartsOf(new byte[] { 0xDE, 0xAD, 0xBE, 0xEF }));

        StowRsOutcome outcome = await receiver.ReceiveAsync(parts, CancellationToken.None);

        Assert.True(outcome.AnyStored);
        Assert.True(outcome.AnyRejected);
        Assert.Equal(202, outcome.StatusCode);

        string xml = StowRsResponse.Write(outcome);
        Assert.Contains("ReferencedSOPSequence", xml);
        Assert.Contains("FailedSOPSequence", xml);
    }

    [Fact]
    public async Task MoreInstancesThanAllowed_IsRefused()
    {
        DicomWebOptions options = WebOptions();
        options.MaxInstancesPerRequest = 1;

        byte[] body = Multipart(
            "boundary-2",
            Serialize(Instance(StudyUid, SopInstanceUid)),
            Serialize(Instance(StudyUid, SopInstanceUid + ".2")));

        DefaultHttpContext context = new DefaultHttpContext();
        context.Request.ContentType = "multipart/related; boundary=boundary-2";
        context.Request.Body = new MemoryStream(body);

        (IReadOnlyList<StowRsPart>? parts, string? error) =
            await StowRsMultipart.ReadAsync(context.Request, options, CancellationToken.None);

        Assert.Null(parts);
        Assert.Contains("MaxInstancesPerRequest", error);
    }

    [Fact]
    public void AnEnabledReceiverWithoutAToken_IsAConfigurationProblem()
    {
        DicomWebOptions options = new DicomWebOptions { Enabled = true, ApiToken = string.Empty };

        IReadOnlyList<string> problems = options.Validate();

        Assert.Contains(problems, p => p.Contains("ApiToken", StringComparison.Ordinal));
    }

    [Fact]
    public void ADisabledReceiver_ReportsNoProblems()
    {
        // The shipped configuration leaves this off; it must not look broken because of it.
        IReadOnlyList<string> problems = new DicomWebOptions { Enabled = false }.Validate();

        Assert.Empty(problems);
    }

    // ---------------------------------------------------------------------------------------------
    // helpers
    // ---------------------------------------------------------------------------------------------

    private StowRsReceiver Receiver()
    {
        GatewayOptions gateway = new GatewayOptions();
        gateway.Dicom.StorageDirectory = _root;
        gateway.Dicom.PatientIdIssuer = "DANPHE";

        IOptions<GatewayOptions> options = Options.Create(gateway);
        DicomInbox inbox = new DicomInbox(options);

        return new StowRsReceiver(inbox, options, new DicomWebState(), NullLogger<StowRsReceiver>.Instance);
    }

    private static DicomWebOptions WebOptions() => new DicomWebOptions
    {
        Enabled = true,
        ApiToken = new string('x', DicomWebOptions.MinimumTokenLength)
    };

    private static async Task<(IReadOnlyList<StowRsPart>? Parts, string? Error)> ReadAsync(byte[] body, string boundary)
    {
        DefaultHttpContext context = new DefaultHttpContext();
        context.Request.ContentType = "multipart/related; type=\"application/dicom\"; boundary=" + boundary;
        context.Request.Body = new MemoryStream(body);

        return await StowRsMultipart.ReadAsync(context.Request, WebOptions(), CancellationToken.None);
    }

    private static List<StowRsPart> PartsOf(byte[] bytes)
        => new List<StowRsPart> { new StowRsPart("application/dicom", bytes) };

    private static DicomFile Instance(string studyUid, string sopInstanceUid) => new DicomFile(Dataset(sopInstanceUid, studyUid));

    private static DicomDataset Dataset(string sopInstanceUid, string? studyUid = null)
    {
        DicomDataset dataset = new DicomDataset(DicomTransferSyntax.ExplicitVRLittleEndian)
        {
            { DicomTag.SOPClassUID, DicomUID.SecondaryCaptureImageStorage },
            { DicomTag.SOPInstanceUID, sopInstanceUid },
            { DicomTag.SeriesInstanceUID, studyUid ?? StudyUid },
            { DicomTag.PatientID, "PAT-0001" },
            { DicomTag.Modality, "OT" }
        };

        if (studyUid is not null)
        {
            dataset.AddOrUpdate(DicomTag.StudyInstanceUID, studyUid);
        }

        return dataset;
    }

    private static byte[] Serialize(DicomFile file)
    {
        using MemoryStream stream = new MemoryStream();
        file.Save(stream);
        return stream.ToArray();
    }

    private static byte[] Multipart(string boundary, params byte[][] parts)
    {
        using MemoryStream stream = new MemoryStream();

        void Write(string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            stream.Write(bytes, 0, bytes.Length);
        }

        foreach (byte[] part in parts)
        {
            Write("--" + boundary + "\r\n");
            Write("Content-Type: application/dicom\r\n\r\n");
            stream.Write(part, 0, part.Length);
            Write("\r\n");
        }

        Write("--" + boundary + "--\r\n");
        return stream.ToArray();
    }
}
