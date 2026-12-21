using System.Runtime.CompilerServices;
using System.Text;
using Danphe.RadiologyGateway.Configuration;
using Danphe.RadiologyGateway.Emr;
using DanpheEMR.Contracts.Radiology;
using FellowOakDicom;
using FellowOakDicom.Network;
using Microsoft.Extensions.Options;

namespace Danphe.RadiologyGateway.Dicom;

/// <summary>
/// Modality worklist service: answers a C-FIND with the exams the EMR has scheduled.
/// </summary>
/// <remarks>
/// <para>
/// <b>The one rule that matters:</b> a failure is never answered as an empty list. An empty C-FIND
/// success tells a technologist "you have no patients today", and they believe it. So the three
/// outcomes are kept apart — matching items (success with datasets), no items (success with none), and
/// a query that could not be answered (failure), which the modality reports as an error.
/// </para>
/// <para>
/// C-ECHO is answered here as well. Every DICOM integration begins with a ping, and an operator who
/// cannot verify reachability without booking an exam will not verify it at all.
/// </para>
/// <para>
/// The SCP never talks to the EMR on the association thread's behalf beyond the query it needs: no
/// caching, because a cached worklist is a schedule that can be wrong in a way nobody can see.
/// </para>
/// </remarks>
internal sealed class MwlScp : DicomService, IDicomServiceProvider, IDicomCFindProvider, IDicomCEchoProvider
{
    private readonly MwlWorklistService _worklist;
    private readonly MwlState _state;
    private readonly GatewayOptions _options;
    private readonly ILogger _logger;

    /// <summary>Created by the fo-dicom server factory through the container.</summary>
    public MwlScp(
        INetworkStream stream,
        Encoding fallbackEncoding,
        ILogger log,
        DicomServiceDependencies dependencies,
        MwlWorklistService worklist,
        MwlState state,
        IOptions<GatewayOptions> options)
        : base(stream, fallbackEncoding, log, dependencies)
    {
        _worklist = worklist;
        _state = state;
        _options = options.Value;
        _logger = log;
    }

    /// <inheritdoc />
    public Task OnReceiveAssociationRequestAsync(DicomAssociation association)
    {
        ArgumentNullException.ThrowIfNull(association);

        // The calling AE is asserted, not authenticated (PS3.8). The allowlist shapes traffic; the
        // network rule is the actual control.
        if (!_options.Mwl.IsCallerAllowed(association.CallingAE))
        {
            string reason = $"Worklist association from AE '{association.CallingAE}' rejected: not in Gateway:Mwl:AllowedCallingAeTitles.";
            _state.RecordFailure(reason);
            _logger.LogWarning("{Reason}", reason);

            return SendAssociationRejectAsync(
                DicomRejectResult.Permanent,
                DicomRejectSource.ServiceUser,
                DicomRejectReason.CallingAENotRecognized);
        }

        foreach (DicomPresentationContext context in association.PresentationContexts)
        {
            if (context.AbstractSyntax == DicomUID.Verification)
            {
                context.AcceptTransferSyntaxes(DicomTransferSyntax.ImplicitVRLittleEndian);
                continue;
            }

            if (context.AbstractSyntax == DicomUID.ModalityWorklistInformationModelFind)
            {
                // Implicit little endian is the floor every worklist SCU speaks; explicit little endian
                // is offered as well because most modern modalities propose it first.
                context.AcceptTransferSyntaxes(
                    DicomTransferSyntax.ImplicitVRLittleEndian,
                    DicomTransferSyntax.ExplicitVRLittleEndian);
                continue;
            }

            context.SetResult(DicomPresentationContextResult.RejectAbstractSyntaxNotSupported);
        }

        _logger.LogInformation("Worklist association accepted from {CallingAE} for {CalledAE}.",
            association.CallingAE, association.CalledAE);

        return SendAssociationAcceptAsync(association);
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<DicomCFindResponse> OnCFindRequestAsync(DicomCFindRequest request)
    {
        // fo-dicom 5.1's C-FIND provider interface takes no cancellation token: a C-CANCEL from the
        // scanner closes the enumeration by tearing down the association, which aborts this iterator.
        CancellationToken cancellationToken = CancellationToken.None;

        ArgumentNullException.ThrowIfNull(request);

        if (request.SOPClassUID != DicomUID.ModalityWorklistInformationModelFind)
        {
            _logger.LogWarning("C-FIND for {SopClass} refused: this listener answers modality worklists only.",
                request.SOPClassUID?.UID);
            yield return new DicomCFindResponse(request, DicomStatus.SOPClassNotSupported);
            yield break;
        }

        MwlOptions options = _options.Mwl;

        string stationAe = string.IsNullOrWhiteSpace(options.ScheduledStationAeTitle)
            ? (Association?.CallingAE ?? options.AeTitle)
            : options.ScheduledStationAeTitle.Trim();

        // A station filter naming another room is answered with nothing, not with this room's list: a
        // scanner that asked for someone else's schedule must not receive ours.
        string? requestedStation = MwlWorklistService.ReadRequestedStation(request);
        if (!string.IsNullOrWhiteSpace(requestedStation)
            && !string.Equals(requestedStation.Trim(), stationAe, StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogInformation(
                "Worklist query from {CallingAE} filtered on station {RequestedStation}; this listener answers for {StationAe}, so the result is empty.",
                Association?.CallingAE, requestedStation, stationAe);

            yield return new DicomCFindResponse(request, DicomStatus.Success);
            yield break;
        }

        WorklistQueryDto query = _worklist.BuildQuery(request);

        WorklistResultDto? result = null;
        string? failure = null;

        try
        {
            result = await _worklist.FetchAsync(query, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // Failure, not an empty list. The modality shows an error and the technologist keeps
            // looking instead of concluding the day is clear. The response is raised outside the
            // catch because an iterator cannot yield from one.
            failure = ex.Message;

            _logger.LogError(ex,
                "Worklist query from {CallingAE} for modality {Modality} could not be answered.",
                Association?.CallingAE, query.Modality);

            _state.RecordFailure(failure);
        }

        if (result is null)
        {
            yield return new DicomCFindResponse(request, DicomStatus.ProcessingFailure);
            yield break;
        }

        int returned = 0;

        foreach (WorklistItemDto item in result.Items)
        {
            string modality = options.ResolveModality(item.ImagingTypeName, item.Modality);

            if (string.IsNullOrWhiteSpace(modality))
            {
                // Unmapped at the gateway because of master data the EMR could not classify either.
                // Counted once by the EMR and skipped here rather than sent without (0008,0060).
                continue;
            }

            if (!string.IsNullOrWhiteSpace(query.Modality)
                && !string.Equals(modality, query.Modality.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            DicomDataset dataset = _worklist.ToDataset(item, modality, stationAe, options.ScheduledStationName);

            returned++;
            yield return new DicomCFindResponse(request, DicomStatus.Pending) { Dataset = dataset };

            if (returned >= options.MaxResults)
            {
                break;
            }
        }

        _state.RecordQuery(returned, result.UnmappedModalityCount);

        _logger.LogInformation(
            "Worklist query from {CallingAE} for modality {Modality} {From:yyyy-MM-dd}..{To:yyyy-MM-dd}: {Returned} item(s), {Unmapped} unmapped.",
            Association?.CallingAE, query.Modality ?? "any", query.FromDate, query.ToDate, returned, result.UnmappedModalityCount);

        yield return new DicomCFindResponse(request, DicomStatus.Success);
    }

    /// <inheritdoc />
    public Task<DicomCEchoResponse> OnCEchoRequestAsync(DicomCEchoRequest request)
        => Task.FromResult(new DicomCEchoResponse(request, DicomStatus.Success));

    /// <inheritdoc />
    public Task OnReceiveAssociationReleaseRequestAsync() => SendAssociationReleaseResponseAsync();

    /// <inheritdoc />
    public void OnReceiveAbort(DicomAbortSource source, DicomAbortReason reason)
        => _logger.LogDebug("Worklist association aborted by {Source}: {Reason}.", source, reason);

    /// <inheritdoc />
    public void OnConnectionClosed(Exception? exception)
    {
        if (exception is not null)
        {
            _logger.LogDebug(exception, "Worklist connection closed with an error.");
        }
    }
}
