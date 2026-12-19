using Danphe.RadiologyGateway.Configuration;
using Danphe.RadiologyGateway.Emr;
using Microsoft.Extensions.Options;

namespace Danphe.RadiologyGateway.Dicom;

/// <summary>
/// Registers staged instances in the EMR study index, retrying from the inbox sidecars.
/// </summary>
/// <remarks>
/// This is why the C-STORE answer does not wait for the EMR: storage and indexing are separate
/// promises. A failed index call leaves the sidecar in place, so the study is registered on the next
/// pass instead of being silently lost — the "persist before acknowledging" rule from
/// <c>references/testing-and-ops.md</c>.
/// </remarks>
internal sealed class InboxRegistrationService : BackgroundService
{
    private readonly IOptions<GatewayOptions> _options;
    private readonly DicomInbox _inbox;
    private readonly DicomScpState _state;
    private readonly EmrIntegrationClient _emr;
    private readonly ILogger<InboxRegistrationService> _logger;

    public InboxRegistrationService(
        IOptions<GatewayOptions> options,
        DicomInbox inbox,
        DicomScpState state,
        EmrIntegrationClient emr,
        ILogger<InboxRegistrationService> logger)
    {
        _options = options;
        _inbox = inbox;
        _state = state;
        _emr = emr;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        DicomScpOptions dicom = _options.Value.Dicom;
        if (!dicom.Enabled)
        {
            return;
        }

        TimeSpan interval = TimeSpan.FromSeconds(dicom.RegistrationPollSeconds);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(interval, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            IReadOnlyList<PendingRegistration> pending = _inbox.EnumeratePending();
            if (pending.Count == 0)
            {
                continue;
            }

            foreach (PendingRegistration item in pending)
            {
                if (stoppingToken.IsCancellationRequested)
                {
                    return;
                }

                try
                {
                    var result = await _emr.RegisterStudyAsync(item.Registration, stoppingToken).ConfigureAwait(false);
                    _inbox.MarkRegistered(item);
                    _state.RecordRegistered();

                    _logger.LogInformation(
                        "Registered study {StudyInstanceUid}: index {StudyIndexId}, created={Created}, matched={Matched}.",
                        item.Registration.StudyInstanceUID, result.StudyIndexId, result.Created, result.Matched);
                }
                catch (Exception ex)
                {
                    // One failure means the EMR is probably unreachable; stop this pass rather than
                    // hammering it once per staged instance, and keep every sidecar for the next one.
                    _state.RecordRegistrationFailure("Registration failed: " + ex.Message);
                    _logger.LogWarning(ex,
                        "Registration of study {StudyInstanceUid} failed; {Pending} instance(s) still pending.",
                        item.Registration.StudyInstanceUID, pending.Count);
                    break;
                }
            }
        }
    }
}
