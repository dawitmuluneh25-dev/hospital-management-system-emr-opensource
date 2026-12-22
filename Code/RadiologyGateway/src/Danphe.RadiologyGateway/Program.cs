using System.Net;
using System.Text;
using Danphe.RadiologyGateway.Configuration;
using Danphe.RadiologyGateway.Dicom;
using Danphe.RadiologyGateway.Emr;
using Danphe.RadiologyGateway.Hl7;
using DanpheEMR.Contracts.Radiology;
using Danphe.RadiologyGateway.Hosting;
using Danphe.RadiologyGateway.Reconciliation;
using Danphe.RadiologyGateway.Security;
using FellowOakDicom;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

// Radiology Integration Gateway (RIG) — phase 1 host.
// Out-of-process by design (plan §5.3): IIS recycles app pools, DICOM/HL7 libraries need a modern
// target, and modality/RIS traffic must not be routed through the web tier.

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

// Run as a Windows Service when started by the service control manager. `UseWindowsService` is a
// no-op in a console session, which is how it is run during development and in tests.
builder.Host.UseWindowsService(serviceOptions => serviceOptions.ServiceName = "DanpheRadiologyGateway");

// Capability sweep mode (`--probe-pacs`): asks the archive what it accepts and exits. This runs
// before any host is built, so an operator can put it on a maintenance window without starting a
// listener, opening a port or touching the queue.
if (args.Any(arg => string.Equals(arg, "--probe-pacs", StringComparison.OrdinalIgnoreCase)))
{
    return await PacsProbeRunner.RunAsync(builder.Configuration, Console.Out, CancellationToken.None);
}

// Bind to the admin listener before Build so the URL comes from configuration, not a command line.
string adminUrl = builder.Configuration[$"{GatewayOptions.SectionName}:Admin:Url"] ?? "http://127.0.0.1:8081";
builder.WebHost.UseUrls(adminUrl);

builder.Services.Configure<GatewayOptions>(builder.Configuration.GetSection(GatewayOptions.SectionName));

// Cross-origin read policy for the viewer proxy. The EMR's viewer page is served from the EMR origin and
// fetches the gateway's origin, so without this the browser refuses the response and the page shows
// "Failed to fetch" while the gateway answers 200 to everything else — which is exactly how it failed the
// first time it was opened in a browser. The origin list is configuration: empty means same-origin only,
// which is what a deployment behind one reverse proxy wants.
string[] viewerOrigins = builder.Configuration
    .GetSection($"{GatewayOptions.SectionName}:Viewer:AllowedOrigins")
    .Get<string[]>() ?? Array.Empty<string>();

builder.Services.AddCors(cors => cors.AddPolicy(ViewerOptions.CorsPolicyName, policy =>
{
    policy
        .WithOrigins(viewerOrigins)
        .WithMethods("GET")
        .WithHeaders("Authorization", "Accept");
}));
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

// Inbound DIMSE. The inbox and its counters are singletons because the SCP, the retry loop, the
// registration loop and /health must all observe the same state.
builder.Services.AddSingleton<DicomScpState>();
builder.Services.AddSingleton<DicomWebState>();
builder.Services.AddSingleton<ViewerState>();
builder.Services.AddSingleton<Hl7State>();
builder.Services.AddSingleton<MwlState>();
builder.Services.AddSingleton<Hl7Inbox>();
builder.Services.AddSingleton<DicomForwardState>();
builder.Services.TryAddSingleton<DicomInbox>();
builder.Services.TryAddSingleton<DicomForwardQueue>();
// Inbound DICOMweb shares the inbox and queue above, so both transports stage and forward through
// one path instead of growing a second route into the archive.
builder.Services.AddSingleton<StowRsReceiver>();
// A dedicated client: STOW-RS posts large bodies to the archive, and sharing the EMR client's handler
// would couple archive timeouts to EMR ones.
builder.Services.AddHttpClient<StowRsClient>();
// The viewer proxy talks to the archive itself. A named client would do for one call site; a typed
// client keeps the handler lifetime and the base address out of the calling code.
builder.Services.AddHttpClient<DicomWebProxy>();
builder.Services.AddSingleton<DicomForwarder>();
builder.Services.AddSingleton<DicomQueryClient>();
builder.Services.AddSingleton<ReconciliationState>();
builder.Services.AddHostedService<DicomScpHost>();
builder.Services.AddHostedService<InboxRegistrationService>();
builder.Services.AddHostedService<DicomForwardService>();
builder.Services.AddHostedService<ReconciliationService>();
// Inbound HL7 v2 over MLLP: ADT and ORU arrive from the RIS/HIS, and the message log is the audit trail.
builder.Services.AddHostedService<MllpListener>();
// Propagates staged ADT messages to the EMR; the sender's ACK never waits on the EMR.
builder.Services.AddHostedService<Hl7RegistrationService>();
// Outbound results: the mirror image. The EMR queues an ORU^R01, this sends it and reports back what
// the peer said; the delivery state of record lives in the EMR, not in this process.
builder.Services.AddSingleton<ResultDeliveryState>();
builder.Services.AddSingleton<MllpClient>();
builder.Services.AddSingleton<Hl7DeadLetterStore>();
builder.Services.AddHostedService<ResultDeliveryService>();
// Modality worklist (Phase 5): a scanner asks what it is scheduled to perform, and the answer comes
// from the EMR's own requisitions. Separate listener and separate port from C-STORE on purpose.
builder.Services.AddSingleton<MwlWorklistService>();
builder.Services.AddHostedService<MwlHost>();

WebApplication app = builder.Build();

GatewayOptions dicomOptions = app.Services.GetRequiredService<IOptions<GatewayOptions>>().Value;

if (dicomOptions.Dicom.Enabled || dicomOptions.Mwl.Enabled)
{
    // fo-dicom resolves the SCP's constructor from its own global container, so the app's
    // singletons are registered into it by instance — that is what keeps the counters shared
    // between the listener, the retry loop and /health.
    //
    // Built once for both listeners: fo-dicom's container is process-wide, so a second Build() would
    // replace the first one's registrations and leave the C-STORE SCP resolving a worklist state.
    new DicomSetupBuilder()
        .RegisterServices(services =>
        {
            services
                .AddFellowOakDicom()
                .AddLogging()
                .AddSingleton(app.Services.GetRequiredService<DicomInbox>())
                .AddSingleton(app.Services.GetRequiredService<DicomScpState>())
                .AddSingleton(app.Services.GetRequiredService<IOptions<GatewayOptions>>());

            if (dicomOptions.Mwl.Enabled)
            {
                services
                    .AddSingleton(app.Services.GetRequiredService<MwlState>())
                    .AddSingleton(app.Services.GetRequiredService<MwlWorklistService>());
            }
        })
        .SkipValidation()
        .Build();
}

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

app.MapGet("/health", (
    GatewayHealthState state,
    DicomScpState dicom,
    DicomWebState dicomWeb,
    Hl7State hl7,
    ResultDeliveryState hl7Outbound,
    MwlState mwl,
    ViewerState viewer,
    DicomForwardState forward,
    DicomForwardQueue forwardQueue,
    ReconciliationState reconciliation,
    IOptions<GatewayOptions> gateway,
    TimeProvider clock) =>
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
        dicom = new
        {
            enabled = gateway.Value.Dicom.Enabled,
            listening = dicom.Listening,
            aeTitle = dicom.AeTitle,
            port = dicom.Port,
            instancesReceived = dicom.InstancesReceived,
            instancesRejected = dicom.InstancesRejected,
            registrationsSucceeded = dicom.RegistrationsSucceeded,
            registrationFailures = dicom.RegistrationFailures,
            lastInstanceUtc = dicom.LastInstanceUtc,
            lastError = dicom.LastError
        },
        dicomWeb = new
        {
            enabled = gateway.Value.DicomWeb.Enabled,
            path = gateway.Value.DicomWeb.StudiesPath,
            // A cleartext receiver is a lab configuration. Surfaced here so it cannot be left on
            // unnoticed, the same way the outbound side reports its transport.
            cleartextAllowed = gateway.Value.DicomWeb.AllowCleartext,
            requests = dicomWeb.Requests,
            instancesAccepted = dicomWeb.InstancesAccepted,
            instancesRejected = dicomWeb.InstancesRejected,
            lastRequestUtc = dicomWeb.LastRequestUtc,
            lastError = dicomWeb.LastError
        },
        hl7 = new
        {
            enabled = gateway.Value.Hl7.Enabled,
            listening = hl7.Listening,
            bind = hl7.BindAddress,
            port = hl7.Port,
            messagesReceived = hl7.MessagesReceived,
            acksSent = hl7.AcksSent,
            naksSent = hl7.NaksSent,
            lastMessageType = hl7.LastMessageType,
            lastMessageUtc = hl7.LastMessageUtc,
            lastError = hl7.LastError,
            adtRegistered = hl7.AdtRegistered,
            registrationFailures = hl7.RegistrationFailures,
            lastRegistrationUtc = hl7.LastRegistrationUtc,
            lastRegistrationError = hl7.LastRegistrationError
        },
        hl7Outbound = new
        {
            enabled = gateway.Value.Hl7Outbound.Enabled,
            running = hl7Outbound.Running,
            target = hl7Outbound.Target,
            // Cleartext to a non-loopback peer is a configuration problem, and Validate() reports it;
            // surfaced here as well so it is visible without reading the log.
            cleartextPermitted = !gateway.Value.Hl7Outbound.UseTls,
            polls = hl7Outbound.Polls,
            sent = hl7Outbound.Sent,
            failures = hl7Outbound.Failures,
            deadLettered = hl7Outbound.DeadLettered,
            lastSuccessUtc = hl7Outbound.LastSuccessUtc,
            lastError = hl7Outbound.LastError
        },
        viewer = new
        {
            enabled = gateway.Value.Viewer.Enabled,
            prefix = gateway.Value.Viewer.Prefix,
            upstream = gateway.Value.Viewer.PacsDicomWebBaseUrl,
            cleartextPermitted = gateway.Value.Viewer.AllowCleartext,
            requests = viewer.Requests,
            failures = viewer.Failures,
            bytesForwarded = viewer.BytesForwarded,
            lastSuccessUtc = viewer.LastSuccessUtc,
            lastError = viewer.LastError
        },
        worklist = new
        {
            enabled = gateway.Value.Mwl.Enabled,
            listening = mwl.Listening,
            aeTitle = mwl.AeTitle,
            port = mwl.Port,
            queries = mwl.Queries,
            itemsReturned = mwl.ItemsReturned,
            failures = mwl.Failures,
            unmappedSkipped = mwl.UnmappedSkipped,
            lastQueryUtc = mwl.LastQueryUtc,
            lastError = mwl.LastError
        },
        pacs = new
        {
            enabled = gateway.Value.Pacs.Enabled,
            running = forward.Running,
            target = forward.Target,
            pending = forwardQueue.PendingCount(),
            sent = forward.Sent,
            failures = forward.Failures,
            deadLettered = forward.DeadLettered,
            deadLetterOnDisk = forwardQueue.DeadLetterCount(),
            lastSuccessUtc = forward.LastSuccessUtc,
            lastError = forward.LastError
        },
        reconciliation = new
        {
            enabled = gateway.Value.Reconciliation.Enabled,
            running = reconciliation.Running,
            lastRunUtc = reconciliation.LastRunUtc,
            lastCleanUtc = reconciliation.LastCleanUtc,
            matched = reconciliation.Matched,
            missingInArchive = reconciliation.MissingInArchive,
            missingInIndex = reconciliation.MissingInIndex,
            truncated = reconciliation.Truncated,
            runs = reconciliation.Runs,
            failures = reconciliation.Failures,
            lastReportPath = reconciliation.LastReportPath,
            lastError = reconciliation.LastError
        },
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

app.MapGet("/metrics", (
    GatewayHealthState state,
    DicomScpState dicomState,
    DicomForwardState forwardState,
    DicomForwardQueue forwardQueue,
    ReconciliationState reconciliationState,
    ResultDeliveryState hl7OutboundState,
    MwlState mwlState,
    ViewerState viewerState,
    ServiceTokenProvider tokens,
    IOptions<GatewayOptions> gateway,
    TimeProvider clock) =>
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
    Append("danphe_rig_dicom_listening", dicomState.Listening ? 1 : 0, "1 when the C-STORE SCP is bound.");
    Append("danphe_rig_dicom_instances_received_total", dicomState.InstancesReceived, "Instances staged by the C-STORE SCP.");
    Append("danphe_rig_dicom_instances_rejected_total", dicomState.InstancesRejected, "Instances refused by the C-STORE SCP.");
    Append("danphe_rig_dicom_registrations_succeeded_total", dicomState.RegistrationsSucceeded, "Studies registered in the EMR index.");
    Append("danphe_rig_dicom_registration_failures_total", dicomState.RegistrationFailures, "Registration attempts that failed and remain pending.");
    Append("danphe_rig_pacs_forwarding_running", forwardState.Running ? 1 : 0, "1 when the outbound queue worker is running.");
    Append("danphe_rig_pacs_pending", forwardQueue.PendingCount(), "Staged instances still owed to the archive.");
    Append("danphe_rig_pacs_dead_letter", forwardQueue.DeadLetterCount(), "Instances dead-lettered and awaiting an operator.");
    Append("danphe_rig_pacs_sent_total", forwardState.Sent, "Instances the archive acknowledged with Success.");
    Append("danphe_rig_pacs_failures_total", forwardState.Failures, "Delivery attempts that failed and were rescheduled.");
    Append("danphe_rig_pacs_dead_lettered_total", forwardState.DeadLettered, "Instances dead-lettered since start.");
    Append("danphe_rig_reconciliation_running", reconciliationState.Running ? 1 : 0, "1 when the reconciliation sweep is scheduled.");
    Append("danphe_rig_reconciliation_runs_total", reconciliationState.Runs, "Reconciliation passes completed.");
    Append("danphe_rig_reconciliation_failures_total", reconciliationState.Failures, "Reconciliation passes that failed before comparing.");
    Append("danphe_rig_reconciliation_matched", reconciliationState.Matched, "Studies present in both the index and the archive, last pass.");
    Append("danphe_rig_reconciliation_missing_in_archive", reconciliationState.MissingInArchive, "Indexed studies the archive did not report, last pass.");
    Append("danphe_rig_reconciliation_missing_in_index", reconciliationState.MissingInIndex, "Archived studies the index did not hold, last pass.");
    Append("danphe_rig_hl7_outbound_running", hl7OutboundState.Running ? 1 : 0, "1 when outbound ORU^R01 delivery is active.");
    Append("danphe_rig_hl7_outbound_sent_total", hl7OutboundState.Sent, "Results the RIS acknowledged with AA.");
    Append("danphe_rig_hl7_outbound_failures_total", hl7OutboundState.Failures, "Delivery attempts that did not land and remain queued.");
    Append("danphe_rig_hl7_outbound_dead_lettered_total", hl7OutboundState.DeadLettered, "Results parked because retries were exhausted or the payload could not be sent.");
    Append("danphe_rig_viewer_requests_total", viewerState.Requests, "QIDO-RS and WADO-RS reads proxied to the archive.");
    Append("danphe_rig_viewer_failures_total", viewerState.Failures, "Viewer reads that could not reach or read the archive.");
    Append("danphe_rig_viewer_bytes_forwarded_total", viewerState.BytesForwarded, "Response bytes the viewer proxy forwarded.");
    Append("danphe_rig_mwl_listening", mwlState.Listening ? 1 : 0, "1 when the modality worklist listener is bound.");
    Append("danphe_rig_mwl_queries_total", mwlState.Queries, "C-FIND worklist requests answered.");
    Append("danphe_rig_mwl_items_returned_total", mwlState.ItemsReturned, "Scheduled steps returned across all worklist responses.");
    Append("danphe_rig_mwl_failures_total", mwlState.Failures, "Worklist requests answered with a failure rather than an empty list.");
    Append("danphe_rig_mwl_unmapped_skipped_total", mwlState.UnmappedSkipped, "Scheduled orders skipped because their imaging type maps to no DICOM modality.");

    return Results.Text(builder.ToString(), "text/plain; version=0.0.4");
});

// ------------------------------------------------------------------------------------------------
// Operator surface for the outbound queue. Loopback is enforced per request as well as by binding:
// an operator who points Admin:Url at 0.0.0.0 should not thereby hand the network a file-write
// primitive hidden behind a requeue call.
// ------------------------------------------------------------------------------------------------

app.MapGet("/admin/outbox", (DicomForwardQueue queue, HttpContext http) =>
{
    if (!IsLoopback(http))
    {
        return Results.StatusCode(403);
    }

    IReadOnlyList<DeadLetterItem> dead = queue.EnumerateDeadLetters();

    return Results.Json(new
    {
        pending = queue.PendingCount(),
        deadLetterCount = dead.Count,
        deadLetters = dead.Select(item => new
        {
            instancePath = item.InstancePath,
            attempts = item.Attempts,
            lastError = item.LastError,
            deadLetteredUtc = item.DeadLetteredUtc
        })
    });
});

app.MapPost("/admin/outbox/requeue", (RequeueRequest? request, DicomForwardQueue queue, HttpContext http) =>
{
    if (!IsLoopback(http))
    {
        return Results.StatusCode(403);
    }

    // Without a body the safe default is "do nothing": a bare POST must not silently re-send the whole
    // dead-letter pile into a archive that may still be broken.
    if (request is null || (!request.All && (request.InstancePaths is null || request.InstancePaths.Length == 0)))
    {
        return Results.BadRequest(new
        {
            error = "Specify either { \"all\": true } or { \"instancePaths\": [\"<path>\", ...] } from GET /admin/outbox."
        });
    }

    int requeued = 0;
    var refused = new List<string>();

    if (request.All)
    {
        requeued = queue.RequeueAll();
        refused.AddRange(queue.EnumerateDeadLetters().Select(item => item.SidecarPath));
    }
    else
    {
        foreach (string path in request.InstancePaths!)
        {
            if (queue.Requeue(path))
            {
                requeued++;
            }
            else
            {
                refused.Add(path);
            }
        }
    }

    return Results.Json(new
    {
        requeued,
        refused,
        pending = queue.PendingCount(),
        deadLetterCount = queue.DeadLetterCount()
    });
});

// ------------------------------------------------------------------------------------------------
// Inbound DICOMweb (STOW-RS). Mounted only when enabled. Two controls are deliberate: a shared bearer
// token, and cleartext refused unless the lab flag is set. This endpoint writes patient images to disk,
// so an unauthenticated or plaintext variant would be a data-ingest hole rather than a convenience.
// ------------------------------------------------------------------------------------------------
if (options.DicomWeb.Enabled)
{
    app.MapPost(options.DicomWeb.StudiesPath, async (
        HttpContext http,
        StowRsReceiver receiver,
        DicomWebState webState,
        TimeProvider clock) =>
    {
        webState.RecordRequest(clock.GetUtcNow().UtcDateTime);

        if (!http.Request.IsHttps && !options.DicomWeb.AllowCleartext)
        {
            return Results.Json(
                new { error = "STOW-RS requires TLS. Set Gateway:DicomWeb:AllowCleartext=true only for an isolated lab." },
                statusCode: StatusCodes.Status403Forbidden);
        }

        if (!HasValidToken(http, options.DicomWeb.ApiToken))
        {
            // Deliberately no distinction between a missing and a wrong token: a sender has no
            // business learning which of the two it got wrong.
            return Results.Json(
                new { error = "A valid bearer token is required." },
                statusCode: StatusCodes.Status401Unauthorized);
        }

        (IReadOnlyList<StowRsPart>? parts, string? error) =
            await StowRsMultipart.ReadAsync(http.Request, options.DicomWeb, http.RequestAborted);

        if (parts is null)
        {
            webState.RecordRejected(error ?? "Unreadable request body.");
            return Results.Json(new { error }, statusCode: StatusCodes.Status400BadRequest);
        }

        StowRsOutcome outcome = await receiver.ReceiveAsync(parts, http.RequestAborted);

        // The status is derived from the outcome, so a sender cannot be told "stored" for an object
        // that never reached the disk, nor "partial" when nothing was written at all.
        return Results.Content(
            StowRsResponse.Write(outcome),
            StowRsResponse.ContentType,
            statusCode: outcome.StatusCode);
    });

    app.Logger.LogInformation("Inbound DICOMweb (STOW-RS) accepting stores on {Path}.", options.DicomWeb.StudiesPath);
}

// ------------------------------------------------------------------------------------------------
// Viewer read proxy (QIDO-RS + WADO-RS). Decision D3 adds a DICOMweb route beside the legacy
// Cornerstone viewer rather than replacing it, and this is the server half of that route.
//
// Read-only by construction: no STOW, no delete, no stored query. The caller cannot supply a path or a
// query string that is forwarded raw — every URL is rebuilt from validated segments — so this cannot be
// turned into an open proxy by encoding tricks.
// ------------------------------------------------------------------------------------------------
if (options.Viewer.Enabled)
{
    string routeroot = options.Viewer.Prefix.TrimEnd('/');

    // Scoped to the proxy's own path base: the outbound-queue admin routes must not start answering
    // CORS preflights just because the viewer can.
    app.UseWhen(
        context => context.Request.Path.StartsWithSegments(routeroot),
        branch => branch.UseCors(ViewerOptions.CorsPolicyName));

    async Task<IResult> ProxyAsync(
        HttpContext http,
        DicomWebProxy proxy,
        ViewerState viewerState,
        IReadOnlyList<string> segments,
        string accept)
    {
        // Two kinds of credential, one rule: an operator token can search and read anything, a viewer
        // token can read exactly the study it names and nothing else. The study comes from the route
        // rather than from the caller, so it cannot be talked out of the check.
        string? requestedStudy = segments.Count > 1 && string.Equals(segments[0], "studies", StringComparison.Ordinal)
            ? segments[1]
            : null;

        string bearer = http.Request.Headers.Authorization.ToString();
        if (bearer.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            bearer = bearer.Substring("Bearer ".Length).Trim();
        }

        if (!ViewerTokenGate.TryAuthorise(bearer, options, requestedStudy, out _, out string refusal))
        {
            return Results.Json(
                new { error = refusal },
                statusCode: StatusCodes.Status401Unauthorized);
        }

        string url;
        try
        {
            var query = new List<KeyValuePair<string, string?>>();
            foreach (KeyValuePair<string, Microsoft.Extensions.Primitives.StringValues> pair in http.Request.Query)
            {
                foreach (string? value in pair.Value)
                {
                    query.Add(new KeyValuePair<string, string?>(pair.Key, value));
                }
            }

            url = proxy.BuildUrl(segments, query);
        }
        catch (ViewerProxyException ex)
        {
            return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status400BadRequest);
        }

        try
        {
            DicomWebProxy.ProxyResult result = await proxy
                .GetAsync(url, accept, http.RequestAborted)
                .ConfigureAwait(false);

            http.Response.StatusCode = (int)result.Status;
            http.Response.ContentType = result.ContentType ?? "application/dicom+json";

            await http.Response.Body
                .WriteAsync(result.Body, http.RequestAborted)
                .ConfigureAwait(false);

            return Results.Empty;
        }
        catch (ViewerProxyException ex)
        {
            // 502 rather than an empty 200: a viewer that cannot reach the archive must show an error,
            // not a study list that looks empty.
            return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status502BadGateway);
        }
    }

    app.MapGet(routeroot + "/studies", (HttpContext http, DicomWebProxy proxy, ViewerState state) =>
        ProxyAsync(http, proxy, state, new[] { "studies" }, "application/dicom+json"));

    app.MapGet(routeroot + "/studies/{study}", (string study, HttpContext http, DicomWebProxy proxy, ViewerState state) =>
        DicomWebProxy.IsUid(study)
            ? ProxyAsync(http, proxy, state, new[] { "studies", study, "metadata" }, "application/dicom+json")
            : Task.FromResult(Results.Json(new { error = "StudyInstanceUID is not a UID." }, statusCode: StatusCodes.Status400BadRequest)));

    app.MapGet(routeroot + "/studies/{study}/series", (string study, HttpContext http, DicomWebProxy proxy, ViewerState state) =>
        DicomWebProxy.IsUid(study)
            ? ProxyAsync(http, proxy, state, new[] { "studies", study, "series" }, "application/dicom+json")
            : Task.FromResult(Results.Json(new { error = "StudyInstanceUID is not a UID." }, statusCode: StatusCodes.Status400BadRequest)));

    app.MapGet(routeroot + "/studies/{study}/series/{series}/instances",
        (string study, string series, HttpContext http, DicomWebProxy proxy, ViewerState state) =>
            DicomWebProxy.IsUid(study) && DicomWebProxy.IsUid(series)
                ? ProxyAsync(http, proxy, state, new[] { "studies", study, "series", series, "instances" }, "application/dicom+json")
                : Task.FromResult(Results.Json(new { error = "A UID is malformed." }, statusCode: StatusCodes.Status400BadRequest)));

    // WADO-RS instance and frame retrieval return DICOM binary, so the Accept header is passed through
    // rather than forced to JSON: a viewer asking for a transfer syntax must get that syntax or an error.
    app.MapGet(routeroot + "/studies/{study}/series/{series}/instances/{instance}",
        (string study, string series, string instance, HttpContext http, DicomWebProxy proxy, ViewerState state) =>
            DicomWebProxy.IsUid(study) && DicomWebProxy.IsUid(series) && DicomWebProxy.IsUid(instance)
                ? ProxyAsync(
                    http,
                    proxy,
                    state,
                    new[] { "studies", study, "series", series, "instances", instance },
                    http.Request.Headers.Accept.ToString() is { Length: > 0 } accept ? accept : "application/dicom")
                : Task.FromResult(Results.Json(new { error = "A UID is malformed." }, statusCode: StatusCodes.Status400BadRequest)));

    app.MapGet(routeroot + "/studies/{study}/series/{series}/instances/{instance}/frames/{frames}",
        (string study, string series, string instance, string frames, HttpContext http, DicomWebProxy proxy, ViewerState state) =>
            DicomWebProxy.IsUid(study) && DicomWebProxy.IsUid(series) && DicomWebProxy.IsUid(instance) && DicomWebProxy.IsFrameList(frames)
                ? ProxyAsync(
                    http,
                    proxy,
                    state,
                    new[] { "studies", study, "series", series, "instances", instance, "frames", frames },
                    http.Request.Headers.Accept.ToString() is { Length: > 0 } accept ? accept : "multipart/related; type=\"application/octet-stream\"")
                : Task.FromResult(Results.Json(new { error = "A UID or the frame list is malformed." }, statusCode: StatusCodes.Status400BadRequest)));

    // A rendered instance is the one read a plain <img> can display: one image/jpeg or image/png instead of
    // the multipart DICOM a browser cannot decode without a JS decoder. `rendered` is a dcm4chee extension
    // rather than WADO-RS proper, which is why it is its own route and not what the frames route returns.
    app.MapGet(routeroot + "/studies/{study}/series/{series}/instances/{instance}/rendered",
        (string study, string series, string instance, HttpContext http, DicomWebProxy proxy, ViewerState state) =>
            DicomWebProxy.IsUid(study) && DicomWebProxy.IsUid(series) && DicomWebProxy.IsUid(instance)
                ? ProxyAsync(
                    http,
                    proxy,
                    state,
                    new[] { "studies", study, "series", series, "instances", instance, "rendered" },
                    http.Request.Headers.Accept.ToString() is { Length: > 0 } accept ? accept : "image/jpeg")
                : Task.FromResult(Results.Json(new { error = "A UID is malformed." }, statusCode: StatusCodes.Status400BadRequest)));

    app.Logger.LogInformation(
        "Viewer read proxy mounted on {Prefix} (QIDO-RS + WADO-RS) in front of {Upstream}.",
        options.Viewer.Prefix,
        options.Viewer.PacsDicomWebBaseUrl);
}

app.Logger.LogInformation("Radiology gateway admin listener on {AdminUrl} (/health, /metrics, /admin/outbox).", adminUrl);

// HL7 operator surface. Loopback-only like the DICOM queue beside it, and read-mostly: the only write is a
// replay, which goes through the same EMR endpoints the live path uses rather than a second code path.
app.MapGet("/admin/hl7", async (EmrIntegrationClient emr, HttpContext http) =>
{
    if (!IsLoopback(http))
    {
        return Results.StatusCode(403);
    }

    try
    {
        IList<DeadLetterDto> parked = await emr
            .ListDeadLettersAsync(includeReplayed: false, take: 100, http.RequestAborted)
            .ConfigureAwait(false);

        return Results.Json(new
        {
            parkedCount = parked.Count,
            parked = parked.Select(row => new
            {
                deadLetterId = row.DeadLetterId,
                source = row.Source,
                payloadRef = row.PayloadRef,
                reason = row.Reason,
                firstFailedUtc = row.FirstFailedOn
            })
        });
    }
    catch (EmrIntegrationException ex)
    {
        return Results.Json(new { error = ex.Message }, statusCode: 503);
    }
});

app.MapPost("/admin/hl7/replay", async (
    Hl7ReplayRequest? request,
    EmrIntegrationClient emr,
    Hl7DeadLetterStore store,
    HttpContext http) =>
{
    if (!IsLoopback(http))
    {
        return Results.StatusCode(403);
    }

    // Without ids the safe default is "do nothing": a bare POST must not replay the whole pile into an EMR
    // whose problem may be exactly what parked them.
    if (request is null || request.DeadLetterIds is null || request.DeadLetterIds.Length == 0)
    {
        return Results.BadRequest(new
        {
            error = "Specify { \"deadLetterIds\": [1, 2] } from GET /admin/hl7."
        });
    }

    string replayedBy = string.IsNullOrWhiteSpace(request.ReplayedBy) ? "admin-console" : request.ReplayedBy;
    var results = new List<object>();

    foreach (long id in request.DeadLetterIds)
    {
        try
        {
            IList<DeadLetterDto> rows = await emr
                .ListDeadLettersAsync(includeReplayed: true, take: 200, http.RequestAborted)
                .ConfigureAwait(false);

            DeadLetterDto? row = rows.FirstOrDefault(candidate => candidate.DeadLetterId == id);
            if (row is null)
            {
                results.Add(new { deadLetterId = id, replayed = false, error = "No such dead-letter row." });
                continue;
            }

            string? raw = await store.ReadAsync(row.PayloadRef, http.RequestAborted).ConfigureAwait(false);
            if (raw is null)
            {
                results.Add(new { deadLetterId = id, replayed = false, error = "The parked message is no longer on disk." });
                continue;
            }

            if (!Hl7Message.TryParse(raw, out Hl7Message? message, out string? parseError))
            {
                results.Add(new { deadLetterId = id, replayed = false, error = parseError });
                continue;
            }

            if (Hl7AdtMapper.IsAdt(message!))
            {
                await emr.RecordAdtAsync(
                    Hl7AdtMapper.ToDto(message!, row.PayloadRef!, DateTime.UtcNow),
                    http.RequestAborted).ConfigureAwait(false);
            }
            else if (Hl7OruParser.IsOru(message!))
            {
                if (!Hl7OruParser.TryParse(message!, out ReportIntakeDto? report, out string? reportError))
                {
                    results.Add(new { deadLetterId = id, replayed = false, error = reportError });
                    continue;
                }

                await emr.RecordReportAsync(report!, http.RequestAborted).ConfigureAwait(false);
            }
            else
            {
                results.Add(new
                {
                    deadLetterId = id,
                    replayed = false,
                    error = "Message type " + message!.MessageType + " still has no handler."
                });
                continue;
            }

            DeadLetterResultDto mark = await emr
                .MarkDeadLetterReplayedAsync(id, replayedBy, http.RequestAborted)
                .ConfigureAwait(false);

            results.Add(new { deadLetterId = id, replayed = mark.Replayed, message = mark.Message });
        }
        catch (EmrIntegrationException ex)
        {
            // Left parked on purpose: a replay that failed must stay visible and retryable.
            results.Add(new { deadLetterId = id, replayed = false, error = ex.Message });
        }
    }

    return Results.Json(new { replayedBy, results });
});


await app.RunAsync();

// Ordinary host shutdown. Probe mode above returns its failure count; a served host exits 0.
return 0;

/// <summary>True when the request arrived over loopback; the operator surface is local-only.</summary>
static bool IsLoopback(Microsoft.AspNetCore.Http.HttpContext http)
    => http.Connection.RemoteIpAddress is { } address && IPAddress.IsLoopback(address);

/// <summary>
/// True when the request carries the configured bearer token, compared in constant time.
/// </summary>
/// <remarks>
/// A shared token is a blunt instrument, and it is the honest one here: the gateway has no identity
/// provider for a modality, and the alternative — an unauthenticated store endpoint — is worse. Length
/// is compared first because FixedTimeEquals throws on a length mismatch.
/// </remarks>
static bool HasValidToken(HttpContext http, string expected)
{
    string header = http.Request.Headers.Authorization.ToString();
    const string Scheme = "Bearer ";

    if (header.Length <= Scheme.Length || !header.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase))
    {
        return false;
    }

    byte[] presented = Encoding.UTF8.GetBytes(header[Scheme.Length..].Trim());
    byte[] required = Encoding.UTF8.GetBytes(expected);

    return presented.Length == required.Length
        && System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(presented, required);
}

/// <summary>Body of a re-queue request: everything, or an explicit list from <c>GET /admin/outbox</c>.</summary>
/// <param name="All">Re-queue every dead letter.</param>
/// <param name="InstancePaths">Dead-letter marker paths to re-queue, as returned by the listing.</param>
public sealed record RequeueRequest(bool All, string[]? InstancePaths);

/// <summary>Ids to replay, and who is doing it. The name is audited on each row.</summary>
public sealed record Hl7ReplayRequest(long[]? DeadLetterIds, string? ReplayedBy);