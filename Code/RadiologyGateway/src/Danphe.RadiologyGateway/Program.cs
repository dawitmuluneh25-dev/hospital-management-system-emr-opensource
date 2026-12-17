using System.Text;
using Danphe.RadiologyGateway.Configuration;
using Danphe.RadiologyGateway.Emr;
using Danphe.RadiologyGateway.Hosting;
using Danphe.RadiologyGateway.Security;
using Microsoft.Extensions.Options;

// Radiology Integration Gateway (RIG) — phase 1 host.
// Out-of-process by design (plan §5.3): IIS recycles app pools, DICOM/HL7 libraries need a modern
// target, and modality/RIS traffic must not be routed through the web tier.

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

// Run as a Windows Service when started by the service control manager. `UseWindowsService` is a
// no-op in a console session, which is how it is run during development and in tests.
builder.Host.UseWindowsService(serviceOptions => serviceOptions.ServiceName = "DanpheRadiologyGateway");

// Bind to the admin listener before Build so the URL comes from configuration, not a command line.
string adminUrl = builder.Configuration[$"{GatewayOptions.SectionName}:Admin:Url"] ?? "http://127.0.0.1:8081";
builder.WebHost.UseUrls(adminUrl);

builder.Services.Configure<GatewayOptions>(builder.Configuration.GetSection(GatewayOptions.SectionName));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ServiceTokenProvider>();
builder.Services.AddSingleton<GatewayHealthState>();

builder.Services.AddHttpClient<EmrIntegrationClient>((serviceProvider, client) =>
{
    GatewayOptions options = serviceProvider.GetRequiredService<IOptions<GatewayOptions>>().Value;
    string baseUrl = options.Emr.BaseUrl;

    if (!string.IsNullOrWhiteSpace(baseUrl))
    {
        // Trailing slash matters: without it, relative paths replace the last segment.
        client.BaseAddress = new Uri(baseUrl.EndsWith('/') ? baseUrl : baseUrl + "/", UriKind.Absolute);
    }

    client.Timeout = TimeSpan.FromSeconds(options.Emr.RequestTimeoutSeconds);
});

builder.Services.AddHostedService<EmrHeartbeatService>();

WebApplication app = builder.Build();

GatewayOptions options = app.Services.GetRequiredService<IOptions<GatewayOptions>>().Value;
IReadOnlyList<string> problems = options.Validate();

ILogger startupLogger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Startup");
if (problems.Count > 0)
{
    // Report, do not crash: /health must stay reachable so an operator can see *why* it is unhealthy.
    foreach (string problem in problems)
    {
        startupLogger.LogError("Configuration problem: {Problem}", problem);
    }
}
else
{
    startupLogger.LogInformation("Configuration accepted for {ServiceName} -> {BaseUrl}.",
        options.ServiceName, options.Emr.BaseUrl);
}

app.MapGet("/health", (GatewayHealthState state, IOptions<GatewayOptions> gateway, TimeProvider clock) =>
{
    IReadOnlyList<string> configProblems = gateway.Value.Validate();
    var lastHealth = state.LastHealth;

    string status;
    if (configProblems.Count > 0)
    {
        status = "Unhealthy";
    }
    else if (state.ConsecutiveFailures > 0)
    {
        status = "Degraded";
    }
    else if (state.LastSuccessUtc is null)
    {
        status = "Starting";
    }
    else
    {
        status = "Healthy";
    }

    return Results.Json(new
    {
        status,
        service = gateway.Value.ServiceName,
        startedUtc = state.StartedUtc,
        nowUtc = clock.GetUtcNow(),
        uptimeSeconds = (long)(clock.GetUtcNow() - state.StartedUtc).TotalSeconds,
        configProblems,
        emr = new
        {
            baseUrl = gateway.Value.Emr.BaseUrl,
            lastProbeUtc = state.LastProbeUtc,
            lastSuccessUtc = state.LastSuccessUtc,
            lastErrorUtc = state.LastErrorUtc,
            lastError = state.LastError,
            consecutiveFailures = state.ConsecutiveFailures,
            probeCount = state.ProbeCount,
            failureCount = state.FailureCount,
            integrationEnabled = lastHealth?.IntegrationEnabled,
            databaseReachable = lastHealth?.DatabaseReachable,
            studyCount = lastHealth?.StudyCount,
            unmatchedCount = lastHealth?.UnmatchedCount,
            outboxPendingCount = lastHealth?.OutboxPendingCount,
            deadLetterCount = lastHealth?.DeadLetterCount,
            notes = lastHealth?.Notes
        }
    });
});

app.MapGet("/metrics", (GatewayHealthState state, ServiceTokenProvider tokens, IOptions<GatewayOptions> gateway, TimeProvider clock) =>
{
    var lastHealth = state.LastHealth;
    var builder = new StringBuilder();

    void Append(string name, object value, string help)
    {
        builder.Append("# HELP ").Append(name).Append(' ').Append(help).Append('\n');
        builder.Append("# TYPE ").Append(name).Append(" gauge\n");
        builder.Append(name).Append(' ').Append(value).Append('\n');
    }

    Append("danphe_rig_uptime_seconds", (long)(clock.GetUtcNow() - state.StartedUtc).TotalSeconds, "Gateway process uptime in seconds.");
    Append("danphe_rig_emr_probe_total", state.ProbeCount, "EMR health probes attempted.");
    Append("danphe_rig_emr_probe_failures_total", state.FailureCount, "EMR health probes that failed.");
    Append("danphe_rig_emr_consecutive_failures", state.ConsecutiveFailures, "Consecutive EMR probe failures.");
    Append("danphe_rig_service_tokens_issued_total", tokens.TokensIssued, "Service tokens minted since start.");
    Append("danphe_rig_config_problem_count", gateway.Value.Validate().Count, "Configuration problems detected at runtime.");
    Append("danphe_rig_emr_integration_enabled", lastHealth is null ? 0 : (lastHealth.IntegrationEnabled ? 1 : 0), "Value of Radiology.Integration.Enabled as reported by the EMR.");
    Append("danphe_rig_emr_study_count", lastHealth?.StudyCount ?? 0, "Rows in RAD_INT_Study.");
    Append("danphe_rig_emr_unmatched_count", lastHealth?.UnmatchedCount ?? 0, "Open rows in RAD_INT_UnmatchedStudy.");
    Append("danphe_rig_emr_outbox_pending_count", lastHealth?.OutboxPendingCount ?? 0, "Rows in RAD_INT_Outbox not yet sent.");
    Append("danphe_rig_emr_dead_letter_count", lastHealth?.DeadLetterCount ?? 0, "Rows in RAD_INT_DeadLetter.");

    return Results.Text(builder.ToString(), "text/plain; version=0.0.4");
});

app.Logger.LogInformation("Radiology gateway admin listener on {AdminUrl} (/health, /metrics).", adminUrl);

await app.RunAsync();
