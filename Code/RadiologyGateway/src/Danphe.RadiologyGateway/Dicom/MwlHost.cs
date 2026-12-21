using Danphe.RadiologyGateway.Configuration;
using FellowOakDicom.Network;
using Microsoft.Extensions.Options;

namespace Danphe.RadiologyGateway.Dicom;

/// <summary>
/// Owns the lifetime of the worklist listener: binds it when enabled and configured, and disposes it
/// on shutdown so a restart never hits an address-in-use.
/// </summary>
/// <remarks>
/// A listener that cannot bind must not take <c>/health</c> down with it — the same rule as the
/// C-STORE host. The failure is recorded on <see cref="MwlState"/> and reported, because a worklist
/// port that silently is not there is indistinguishable from a schedule with nothing on it.
/// </remarks>
internal sealed class MwlHost : BackgroundService
{
    private readonly IOptions<GatewayOptions> _options;
    private readonly MwlState _state;
    private readonly ILogger<MwlHost> _logger;

    public MwlHost(IOptions<GatewayOptions> options, MwlState state, ILogger<MwlHost> logger)
    {
        _options = options;
        _state = state;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        MwlOptions mwl = _options.Value.Mwl;

        if (!mwl.Enabled)
        {
            _logger.LogInformation("Gateway:Mwl:Enabled is false; the worklist listener is not started.");
            return;
        }

        IReadOnlyList<string> problems = mwl.Validate(_options.Value.Dicom.Port, _options.Value.Dicom.Enabled);
        if (problems.Count > 0)
        {
            foreach (string problem in problems)
            {
                _logger.LogError("Worklist listener not started: {Problem}", problem);
            }

            _state.RecordFailure(problems[0]);
            return;
        }

        IDicomServer? server = null;
        try
        {
            server = DicomServerFactory.Create<MwlScp>(mwl.AeTitle, mwl.Port);

            _state.Listening = true;
            _state.Port = mwl.Port;
            _state.AeTitle = mwl.AeTitle;

            _logger.LogInformation(
                "Modality worklist listening as AE {AeTitle} on port {Port}; station title {StationAe}; window -{Back}d..+{Ahead}d; max {MaxResults} items; {CallerRule}.",
                mwl.AeTitle,
                mwl.Port,
                string.IsNullOrWhiteSpace(mwl.ScheduledStationAeTitle) ? "(caller's AE)" : mwl.ScheduledStationAeTitle,
                mwl.LookBackDays,
                mwl.LookAheadDays,
                mwl.MaxResults,
                mwl.AllowedCallingAeTitles.Length == 0
                    ? "any calling AE title may query (lab mode)"
                    : $"calling AE titles restricted to {string.Join(", ", mwl.AllowedCallingAeTitles)}");

            await Task.Delay(Timeout.Infinite, stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown.
        }
        catch (Exception ex)
        {
            _state.Listening = false;
            _state.RecordFailure("Worklist listener failed: " + ex.Message);
            _logger.LogError(ex, "Worklist listener failed to start on port {Port}.", mwl.Port);
        }
        finally
        {
            _state.Listening = false;
            server?.Dispose();
        }
    }
}
