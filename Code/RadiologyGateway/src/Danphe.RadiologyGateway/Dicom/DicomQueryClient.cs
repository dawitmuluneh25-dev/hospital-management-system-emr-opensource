using Danphe.RadiologyGateway.Configuration;
using FellowOakDicom;
using FellowOakDicom.Network;
using FellowOakDicom.Network.Client;
using Microsoft.Extensions.Options;

namespace Danphe.RadiologyGateway.Dicom;

/// <summary>Outcome of a study-level C-FIND against the archive.</summary>
/// <param name="StudyInstanceUids">Distinct study UIDs the archive reported.</param>
/// <param name="Truncated">True when the configured cap stopped the sweep early.</param>
public sealed record ArchiveQueryResult(IReadOnlyList<string> StudyInstanceUids, bool Truncated);

/// <summary>
/// Query/retrieve against the archive: C-ECHO for reachability and a study-level C-FIND for
/// reconciliation.
/// </summary>
/// <remarks>
/// <para>
/// C-FIND is the part of DIMSE that every candidate archive supports — Sante, dcm4chee and Orthanc all
/// publish it as an SCP — so this is safe to build before D2 is settled. Only the study level is
/// queried: series and instance enumeration is where a reconciliation sweep turns into a load problem.
/// </para>
/// <para>
/// No filters are applied. A filtered query would be cheaper, but a reconciliation that only looks at
/// studies it already knows about cannot find the ones it does not.
/// </para>
/// </remarks>
public sealed class DicomQueryClient
{
    private readonly IOptions<GatewayOptions> _options;

    /// <summary>Creates the client from the archive configuration (<c>Gateway:Pacs</c>).</summary>
    public DicomQueryClient(IOptions<GatewayOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
    }

    /// <summary>Verifies the archive answers C-ECHO; throws when it does not.</summary>
    public async Task EchoAsync(CancellationToken cancellationToken)
    {
        DicomForwardOptions pacs = _options.Value.Pacs;
        IDicomClient client = CreateClient(pacs, "DANPHE_RIG_QR");

        var request = new DicomCEchoRequest();
        DicomStatus? status = null;
        request.OnResponseReceived += (_, response) => status = response.Status;

        await client.AddRequestAsync(request).ConfigureAwait(false);
        await SendAsync(client, pacs, cancellationToken).ConfigureAwait(false);

        if (status is null || status.State != DicomState.Success)
        {
            throw new DicomForwardException("Archive did not answer C-ECHO with Success.");
        }
    }

    /// <summary>
    /// Lists study instance UIDs held by the archive, capped at <paramref name="maxStudies"/>.
    /// </summary>
    public async Task<ArchiveQueryResult> ListStudyUidsAsync(int maxStudies, CancellationToken cancellationToken)
    {
        DicomForwardOptions pacs = _options.Value.Pacs;
        int cap = Math.Max(1, maxStudies);

        var uids = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        bool truncated = false;
        DicomStatus? finalStatus = null;

        IDicomClient client = CreateClient(pacs, "DANPHE_RIG_QR");

        var request = new DicomCFindRequest(DicomQueryRetrieveLevel.Study);
        request.Dataset.AddOrUpdate(DicomTag.StudyInstanceUID, string.Empty);

        request.OnResponseReceived += (_, response) =>
        {
            if (response.Status.State == DicomState.Pending)
            {
                string uid = response.Dataset?.GetSingleValueOrDefault(DicomTag.StudyInstanceUID, string.Empty)
                    ?? string.Empty;

                if (uid.Length > 0 && seen.Add(uid))
                {
                    if (uids.Count >= cap)
                    {
                        truncated = true;
                        return;
                    }

                    uids.Add(uid);
                }

                return;
            }

            finalStatus = response.Status;
        };

        await client.AddRequestAsync(request).ConfigureAwait(false);
        await SendAsync(client, pacs, cancellationToken).ConfigureAwait(false);

        // A C-FIND that ends in anything but Success is an incomplete picture, not an empty archive.
        if (finalStatus is null || finalStatus.State != DicomState.Success)
        {
            string state = finalStatus is null ? "no status" : finalStatus.State.ToString();
            string code = (finalStatus?.Code ?? 0).ToString("X4");

            throw new DicomForwardException(
                $"Archive C-FIND ended with {state} (0x{code}); reconciliation needs a complete answer.");
        }

        return new ArchiveQueryResult(uids, truncated);
    }

    private static IDicomClient CreateClient(DicomForwardOptions pacs, string queryCallingAe)
    {
        // The query AE is distinct from the storage AE so an archive operator can tell a sweep from
        // clinical traffic in their association log.
        string callingAe = queryCallingAe.Length <= 16 ? queryCallingAe : queryCallingAe[..16];

        return DicomClientFactory.Create(pacs.Host, pacs.Port, pacs.UseTls, callingAe, pacs.CalledAeTitle);
    }

    private static async Task SendAsync(IDicomClient client, DicomForwardOptions pacs, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(pacs.AssociationTimeoutMs);

        try
        {
            await client.SendAsync(deadline.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new DicomForwardException(FormattableString.Invariant(
                $"Archive association timed out after {pacs.AssociationTimeoutMs} ms."));
        }
        catch (DicomException ex)
        {
            throw new DicomForwardException("Archive association failed: " + ex.Message, ex);
        }
    }
}
