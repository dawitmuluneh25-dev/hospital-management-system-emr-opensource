using Danphe.RadiologyGateway.Configuration;
using Danphe.RadiologyGateway.Dicom;

// Live STOW-RS check: posts one DICOM instance with the production StowRsClient and reports the
// delivery verdict. Exit code = number of failed checks (0 = the peer stored the object).

string? url = null;
string? file = null;

for (int i = 0; i < args.Length; i++)
{
    if (args[i] == "--url" && i + 1 < args.Length)
    {
        url = args[++i];
    }
    else if (args[i] == "--file" && i + 1 < args.Length)
    {
        file = args[++i];
    }
}

if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(file))
{
    Console.Error.WriteLine("usage: StowRsLiveCheck --url <stowBaseUrl> --file <dicomFile>");
    return 2;
}

if (!File.Exists(file))
{
    Console.Error.WriteLine($"missing file: {file}");
    return 2;
}

DicomForwardOptions options = new DicomForwardOptions
{
    Enabled = true,
    Transport = DicomForwardOptions.TransportStowRs,
    StowRsBaseUrl = url,
    StowTimeoutMs = 60000
};

using HttpClient http = new HttpClient { Timeout = TimeSpan.FromMilliseconds(options.StowTimeoutMs) };
StowRsClient client = new StowRsClient(http);

int failures = 0;
string target = url.TrimEnd('/') + "/studies";

Console.WriteLine($"POST {target}");
Console.WriteLine($"  <- {Path.GetFileName(file)} ({new FileInfo(file).Length} bytes)");

try
{
    await client.SendAsync(file, options, CancellationToken.None);
    Console.WriteLine("verdict: DELIVERED (2xx and no Failed SOP Sequence)");
}
catch (Exception ex)
{
    // A refusal is a result, not a crash: the harness reports it the way the forwarder would.
    failures++;
    Console.WriteLine($"verdict: NOT DELIVERED -> {ex.GetType().Name}: {ex.Message}");
}

Console.WriteLine(failures == 0 ? "0 failed check(s)." : $"{failures} failed check(s).");
return failures;
