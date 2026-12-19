using Danphe.RadiologyGateway.Configuration;
using FellowOakDicom.Network;
using Microsoft.Extensions.Options;

namespace Danphe.RadiologyGateway.Dicom;

/// <summary>
/// Owns the lifetime of the C-STORE listener: binds it when enabled and configured, and disposes it
/// on shutdown so a restart never hits an address-in-use.
/// </summary>
internal sealed class DicomScpHost : BackgroundService
{
    private readonly IOptions<GatewayOptions> _options;
    private readonly DicomScpState _state;
    private readonly ILogger<DicomScpHost> _logger;

    public DicomScpHost(IOptions<GatewayOptions> options, DicomScpState state, ILogger<DicomScpHost> logger)
    {
        _options = options;
        _state = state;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        DicomScpOptions dicom = _options.Value.Dicom;

        if (!dicom.Enabled)
        {
            _logger.LogInformation("Gateway:Dicom:Enabled is false; the C-STORE listener is not started.");
            return;
        }

        IReadOnlyList<string> problems = dicom.Validate();
        if (problems.Count > 0)
        {
            foreach (string problem in problems)
            {
                _logger.LogError("DICOM listener not started: {Problem}", problem);
            }

            _state.LastError = problems[0];
            return;
        }

        IDicomServer? server = null;
        try
        {
            // AE title first: in fo-dicom 5.x the called AE is a factory argument, not an option.
            server = DicomServerFactory.Create<CStoreScp>(dicom.AeTitle, dicom.Port);

            _state.Listening = true;
            _state.Port = dicom.Port;
            _state.AeTitle = dicom.AeTitle;

            _logger.LogInformation(
                "C-STORE SCP listening as AE {AeTitle} on port {Port}; staging under {Directory}; {CallerRule}.",
                dicom.AeTitle,
                dicom.Port,
                Path.GetFullPath(dicom.StorageDirectory),
                dicom.AllowedCallingAeTitles.Length == 0
                    ? "any calling AE title is accepted (lab mode)"
                    : $"calling AE titles restricted to {string.Join(", ", dicom.AllowedCallingAeTitles)}");

            await Task.Delay(Timeout.Infinite, stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown.
        }
        catch (Exception ex)
        {
            // A listener that cannot bind must not take the health endpoint down with it.
            _state.Listening = false;
            _state.LastError = "DICOM listener failed: " + ex.Message;
            _logger.LogError(ex, "DICOM listener failed to start on port {Port}.", dicom.Port);
        }
        finally
        {
            _state.Listening = false;
            server?.Dispose();
        }
    }
}
