using System.Text.Json;
using Danphe.RadiologyGateway.Configuration;
using Microsoft.Extensions.Configuration;

namespace Danphe.RadiologyGateway.Dicom;

/// <summary>One SOP class in the sweep matrix.</summary>
/// <param name="Name">Name used in the report.</param>
/// <param name="Uid">Abstract syntax UID.</param>
public sealed record SopClassUnderTest(string Name, string Uid);

/// <summary>One transfer syntax in the sweep matrix.</summary>
/// <param name="Name">Short label for the table.</param>
/// <param name="Uid">Transfer syntax UID.</param>
public sealed record TransferSyntaxUnderTest(string Name, string Uid);

/// <summary>
/// The <c>--probe-pacs</c> sweep: asks an archive which SOP classes and transfer syntaxes it accepts,
/// and writes the answer as both a table and a JSON report.
/// </summary>
/// <remarks>
/// <para>
/// Exit code is the number of failed checks, matching the contract-test convention already used in
/// this repository: 0 means the archive accepted the floor (Verification, and Implicit VR Little
/// Endian for every modality SOP class in the matrix).
/// </para>
/// <para>
/// It writes no objects. Every check is an association negotiation, so the sweep is safe to run
/// against a production archive during working hours — which is the only time an operator can get
/// the answer they need.
/// </para>
/// </remarks>
public static class PacsProbeRunner
{
    /// <summary>Modality SOP classes the integration is expected to carry.</summary>
    public static IReadOnlyList<SopClassUnderTest> SopClasses { get; } = new[]
    {
        // Verification SOP Class is 1.2.840.10008.1.1. Writing 1.2.840.10008.1.2.1 here proposes the
        // Explicit VR Little Endian *transfer syntax* as an abstract syntax, which every archive
        // correctly rejects as unsupported — the probe reported our own SCP broken until this was fixed.
        new SopClassUnderTest("Verification (C-ECHO)", "1.2.840.10008.1.1"),
        new SopClassUnderTest("CT Image Storage", "1.2.840.10008.5.1.4.1.1.2"),
        new SopClassUnderTest("MR Image Storage", "1.2.840.10008.5.1.4.1.1.4"),
        new SopClassUnderTest("Ultrasound Image Storage", "1.2.840.10008.5.1.4.1.1.6.1"),
        new SopClassUnderTest("Computed Radiography", "1.2.840.10008.5.1.4.1.1.1"),
        new SopClassUnderTest("Digital X-Ray (Presentation)", "1.2.840.10008.5.1.4.1.1.1.1"),
        new SopClassUnderTest("Secondary Capture", "1.2.840.10008.5.1.4.1.1.7")
    };

    /// <summary>Transfer syntaxes probed for each SOP class.</summary>
    public static IReadOnlyList<TransferSyntaxUnderTest> TransferSyntaxes { get; } = new[]
    {
        new TransferSyntaxUnderTest("ImplLE", "1.2.840.10008.1.2"),
        new TransferSyntaxUnderTest("ExpLE", "1.2.840.10008.1.2.1"),
        new TransferSyntaxUnderTest("ExpBE", "1.2.840.10008.1.2.2"),
        new TransferSyntaxUnderTest("JPEG", "1.2.840.10008.1.2.4.50"),
        new TransferSyntaxUnderTest("JLS", "1.2.840.10008.1.2.4.70"),
        new TransferSyntaxUnderTest("J2K", "1.2.840.10008.1.2.4.90")
    };

    /// <summary>Runs the sweep and returns the failure count.</summary>
    public static async Task<int> RunAsync(IConfiguration configuration, TextWriter output, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(output);

        GatewayOptions options = configuration.GetSection(GatewayOptions.SectionName).Get<GatewayOptions>()
            ?? new GatewayOptions();

        DicomForwardOptions pacs = options.Pacs;

        if (string.IsNullOrWhiteSpace(pacs.Host))
        {
            await output.WriteLineAsync("Gateway:Pacs:Host is not configured; nothing to probe.").ConfigureAwait(false);
            return 1;
        }

        string tls = pacs.UseTls ? " over TLS" : string.Empty;
        await output.WriteLineAsync(FormattableString.Invariant(
            $"Probing {pacs.CalledAeTitle}@{pacs.Host}:{pacs.Port} as {pacs.CallingAeTitle}{tls} — negotiation only, no objects are written."))
            .ConfigureAwait(false);

        var probe = new DicomAssociationProbe();
        var results = new List<ContextProbe>();
        string? associationFailure = null;

        // Chunk so a single association never proposes more contexts than a peer is expected to handle.
        foreach ((string sopUid, string tsUid)[] batch in BuildMatrix()
                     .Chunk(DicomAssociationProbe.MaxContextsPerAssociation))
        {
            AssociationProbe association = await probe.ProbeAsync(
                    pacs.Host,
                    pacs.Port,
                    pacs.CallingAeTitle,
                    pacs.CalledAeTitle,
                    pacs.UseTls,
                    batch.Select(pair => (pair.sopUid, pair.tsUid)).ToArray(),
                    pacs.AssociationTimeoutMs,
                    cancellationToken)
                .ConfigureAwait(false);

            if (!association.Associated)
            {
                associationFailure = association.Failure;

                // One failed association is the answer: the archive is not reachable or refused us.
                break;
            }

            results.AddRange(association.Contexts);
        }

        WriteTable(output, results);

        // A refused association is the answer an operator most often needs, and it used to be filed in the JSON
        // without ever being printed: the console said "No presentation contexts were negotiated", which names
        // the effect and hides the cause. Whoever runs this against a hospital archive gets one line explaining
        // what the archive said, instead of a file to go digging in.
        if (associationFailure is not null)
        {
            await output.WriteLineAsync("Association refused: " + associationFailure).ConfigureAwait(false);
            await output.WriteLineAsync(
                "  Nothing was learned about SOP classes - the archive never accepted the association. Check the " +
                "called AE title, that the port speaks DICOM, and whether it expects TLS (Gateway:Pacs:UseTls).")
                .ConfigureAwait(false);
        }

        string? reportPath = WriteReport(pacs, results, associationFailure);

        int failures = CountFailures(results, associationFailure);

        // The absolute path: the file lands beside the built binary, not in the working directory, and
        // "written under Logs/pacs-probe" sent its first reader looking in the wrong place.
        await output.WriteLineAsync(FormattableString.Invariant(
            $"{failures} failed check(s). Report: {(reportPath ?? "not written")}")).ConfigureAwait(false);

        return failures;
    }

    private static IEnumerable<(string sopUid, string tsUid)> BuildMatrix()
    {
        foreach (SopClassUnderTest sopClass in SopClasses)
        {
            foreach (TransferSyntaxUnderTest transferSyntax in TransferSyntaxes)
            {
                yield return (sopClass.Uid, transferSyntax.Uid);
            }
        }
    }

    private static int CountFailures(IReadOnlyList<ContextProbe> results, string? associationFailure)
    {
        if (associationFailure is not null)
        {
            return 1;
        }

        int failures = 0;

        foreach (SopClassUnderTest sopClass in SopClasses)
        {
            // Verification needs no transfer syntax beyond Implicit VR LE; storage classes need that
            // same floor. Anything else is reported but does not fail the sweep.
            string floor = TransferSyntaxes[0].Uid;
            bool accepted = results.Any(r => r.SopClassUid == sopClass.Uid && r.TransferSyntaxUid == floor && r.Accepted);

            if (!accepted)
            {
                failures++;
            }
        }

        return failures;
    }

    private static void WriteTable(TextWriter output, IReadOnlyList<ContextProbe> results)
    {
        if (results.Count == 0)
        {
            output.WriteLine("No presentation contexts were negotiated.");
            return;
        }

        output.WriteLine();
        output.WriteLine("SOP class                          " + string.Join("  ", TransferSyntaxes.Select(ts => ts.Name.PadLeft(6))));

        foreach (SopClassUnderTest sopClass in SopClasses)
        {
            var cells = new List<string>();

            foreach (TransferSyntaxUnderTest transferSyntax in TransferSyntaxes)
            {
                ContextProbe? hit = results.FirstOrDefault(r =>
                    r.SopClassUid == sopClass.Uid && r.TransferSyntaxUid == transferSyntax.Uid);

                cells.Add((hit is null ? "-" : hit.Accepted ? "yes" : "no").PadLeft(6));
            }

            output.WriteLine(sopClass.Name.PadRight(34) + string.Join("  ", cells));
        }

        output.WriteLine();
    }

    /// <summary>Files the JSON report and returns its absolute path, or null when it could not be written.</summary>
    private static string? WriteReport(
        DicomForwardOptions pacs,
        IReadOnlyList<ContextProbe> results,
        string? associationFailure)
    {
        try
        {
            string directory = Path.Combine(AppContext.BaseDirectory, "Logs", "pacs-probe");
            Directory.CreateDirectory(directory);

            string path = Path.Combine(directory, $"pacs-probe-{DateTime.UtcNow:yyyyMMddTHHmmssZ}.json");
            var report = new
            {
                generatedUtc = DateTime.UtcNow,
                host = pacs.Host,
                port = pacs.Port,
                calledAeTitle = pacs.CalledAeTitle,
                callingAeTitle = pacs.CallingAeTitle,
                tls = pacs.UseTls,
                associationFailure,
                contexts = results.Select(r => new
                {
                    sopClassUid = r.SopClassUid,
                    transferSyntaxUid = r.TransferSyntaxUid,
                    accepted = r.Accepted,
                    reason = r.Reason
                }),
                note = "Negotiation only. No DICOM object was transmitted or stored."
            };

            File.WriteAllText(path, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
            return path;
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            // A report that cannot be filed does not change the verdict already printed, but it must not be
            // reported as written either: the caller prints the path, and "not written" is the honest answer.
            return null;
        }
    }
}
