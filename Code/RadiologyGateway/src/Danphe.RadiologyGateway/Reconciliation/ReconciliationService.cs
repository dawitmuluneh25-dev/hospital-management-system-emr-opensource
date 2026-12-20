using System.Text.Json;
using Danphe.RadiologyGateway.Configuration;
using Danphe.RadiologyGateway.Dicom;
using Danphe.RadiologyGateway.Emr;
using DanpheEMR.Contracts.Radiology;
using Microsoft.Extensions.Options;

namespace Danphe.RadiologyGateway.Reconciliation;

/// <summary>Last-run facts for <c>/health</c> and <c>/metrics</c>.</summary>
public sealed class ReconciliationState
{
    /// <summary>True once a pass is scheduled and running.</summary>
    public bool Running { get; set; }

    /// <summary>UTC start of the last completed pass.</summary>
    public DateTime? LastRunUtc { get; set; }

    /// <summary>UTC time of the last pass that found no differences.</summary>
    public DateTime? LastCleanUtc { get; set; }

    /// <summary>Indexed studies the archive did not report, from the last pass.</summary>
    public int MissingInArchive { get; set; }

    /// <summary>Archived studies the index did not hold, from the last pass.</summary>
    public int MissingInIndex { get; set; }

    /// <summary>Studies present on both sides, from the last pass.</summary>
    public int Matched { get; set; }

    /// <summary>True when the last pass hit a cap and its comparison is partial.</summary>
    public bool Truncated { get; set; }

    /// <summary>Why the last pass failed, if it did.</summary>
    public string? LastError { get; set; }

    /// <summary>Path of the most recent report.</summary>
    public string? LastReportPath { get; set; }

    /// <summary>Completed passes, clean or not.</summary>
    public long Runs { get; set; }

    /// <summary>Passes that failed before producing a comparison.</summary>
    public long Failures { get; set; }
}

/// <summary>
/// Periodic comparison of <c>RAD_INT_Study</c> with what the archive actually holds, written as a
/// JSON report and surfaced on <c>/health</c>.
/// </summary>
/// <remarks>
/// <para>
/// It runs on an interval rather than in response to a store: reconciliation is about the picture over
/// time, and a per-store query would double the archive's association load for no diagnostic gain.
/// </para>
/// <para>
/// The first pass waits one interval. Running at startup would race the very forwards it is meant to
/// audit, and would report yesterday's dead letters as today's missing studies.
/// </para>
/// </remarks>
internal sealed class ReconciliationService : BackgroundService
{
    private static readonly JsonSerializerOptions ReportJson = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = null
    };

    private readonly IOptions<GatewayOptions> _options;
    private readonly EmrIntegrationClient _emr;
    private readonly DicomQueryClient _archive;
    private readonly ReconciliationState _state;
    private readonly TimeProvider _clock;
    private readonly ILogger<ReconciliationService> _logger;

    public ReconciliationService(
        IOptions<GatewayOptions> options,
        EmrIntegrationClient emr,
        DicomQueryClient archive,
        ReconciliationState state,
        TimeProvider clock,
        ILogger<ReconciliationService> logger)
    {
        _options = options;
        _emr = emr;
        _archive = archive;
        _state = state;
        _clock = clock;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        GatewayOptions options = _options.Value;
        ReconciliationOptions reconciliation = options.Reconciliation;

        if (!reconciliation.Enabled)
        {
            _logger.LogInformation("Gateway:Reconciliation:Enabled is false; no sweep is scheduled.");
            return;
        }

        IReadOnlyList<string> problems = reconciliation.Validate();
        if (options.Pacs.Enabled)
        {
            problems = problems.Concat(options.Pacs.Validate()).ToList();
        }

        if (problems.Count > 0)
        {
            foreach (string problem in problems)
            {
                _logger.LogError("Reconciliation not started: {Problem}", problem);
            }

            _state.LastError = problems[0];
            return;
        }

        _state.Running = true;
        TimeSpan interval = TimeSpan.FromMinutes(reconciliation.IntervalMinutes);

        _logger.LogInformation(
            "Reconciliation scheduled every {Minutes} min; reports under {Directory}.",
            reconciliation.IntervalMinutes, ResolveReportDirectory(reconciliation));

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

            try
            {
                await RunOnceAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // A failed sweep must not stop the schedule: tomorrow's pass may be fine, and an
                // operator needs the error on /health rather than a silently stopped job.
                _state.Failures++;
                _state.LastError = ex.Message;
                _logger.LogError(ex, "Reconciliation pass failed.");
            }
        }
    }

    /// <summary>Runs one sweep: read the index, query the archive, compare, write the report.</summary>
    public async Task<ReconciliationResult> RunOnceAsync(CancellationToken cancellationToken)
    {
        GatewayOptions options = _options.Value;
        ReconciliationOptions reconciliation = options.Reconciliation;

        IReadOnlyList<string> indexUids = await ReadIndexAsync(reconciliation, cancellationToken).ConfigureAwait(false);
        bool indexTruncated = indexUids.Count >= reconciliation.MaxIndexRows;

        await _archive.EchoAsync(cancellationToken).ConfigureAwait(false);
        ArchiveQueryResult archive = await _archive
            .ListStudyUidsAsync(reconciliation.MaxArchiveStudies, cancellationToken)
            .ConfigureAwait(false);

        ReconciliationResult result = ReconciliationEngine.Compare(
            indexUids,
            archive.StudyInstanceUids,
            reconciliation.MaxReportedDifferences,
            indexTruncated,
            archive.Truncated);

        _state.Runs++;
        _state.LastRunUtc = _clock.GetUtcNow().UtcDateTime;
        _state.Matched = result.Matched;
        _state.MissingInArchive = result.MissingInArchiveCount;
        _state.MissingInIndex = result.MissingInIndexCount;
        _state.Truncated = result.Truncated;
        _state.LastReportPath = WriteReport(reconciliation, result);

        if (result.Clean)
        {
            _state.LastCleanUtc = _state.LastRunUtc;
            _state.LastError = null;
            _logger.LogInformation(
                "Reconciliation clean: {Matched}/{Archive} studies agree.", result.Matched, result.ArchiveCount);
        }
        else
        {
            _state.LastError =
                $"{result.MissingInArchiveCount} indexed-not-archived, {result.MissingInIndexCount} archived-not-indexed.";

            _logger.LogWarning(
                "Reconciliation found drift: {MissingInArchive} indexed but not archived, {MissingInIndex} archived but not indexed, {Matched} matched. Report {ReportPath}.",
                result.MissingInArchiveCount, result.MissingInIndexCount, result.Matched, _state.LastReportPath);
        }

        return result;
    }

    private async Task<IReadOnlyList<string>> ReadIndexAsync(
        ReconciliationOptions reconciliation,
        CancellationToken cancellationToken)
    {
        var uids = new List<string>();
        long cursor = 0;

        while (uids.Count < reconciliation.MaxIndexRows)
        {
            IList<StudyIndexDto> page = await _emr
                .ListStudiesAsync(cursor, reconciliation.PageSize, cancellationToken)
                .ConfigureAwait(false);

            if (page.Count == 0)
            {
                break;
            }

            foreach (StudyIndexDto row in page)
            {
                if (row.StudyIndexId > cursor)
                {
                    cursor = row.StudyIndexId;
                }

                if (!string.IsNullOrWhiteSpace(row.StudyInstanceUID))
                {
                    uids.Add(row.StudyInstanceUID);
                }
            }

            if (page.Count < reconciliation.PageSize)
            {
                break;
            }
        }

        return uids;
    }

    private string? WriteReport(ReconciliationOptions reconciliation, ReconciliationResult result)
    {
        try
        {
            string directory = ResolveReportDirectory(reconciliation);
            Directory.CreateDirectory(directory);

            string path = Path.Combine(directory, $"reconciliation-{_clock.GetUtcNow():yyyyMMddTHHmmssZ}.json");
            var report = new
            {
                generatedUtc = _clock.GetUtcNow().UtcDateTime,
                indexCount = result.IndexCount,
                archiveCount = result.ArchiveCount,
                matched = result.Matched,
                missingInArchiveCount = result.MissingInArchiveCount,
                missingInIndexCount = result.MissingInIndexCount,
                truncated = result.Truncated,
                missingInArchive = result.MissingInArchive,
                missingInIndex = result.MissingInIndex,
                note = "Report only. Nothing was re-sent, deleted or re-registered."
            };

            File.WriteAllText(path, JsonSerializer.Serialize(report, ReportJson));
            return path;
        }
        catch (IOException ex)
        {
            // The comparison happened; failing to file it must not discard the result.
            _logger.LogWarning(ex, "Reconciliation report could not be written.");
            return null;
        }
    }

    /// <summary>Anchors the report directory to the application directory, never the working directory.</summary>
    private static string ResolveReportDirectory(ReconciliationOptions reconciliation)
        => Path.GetFullPath(
            Path.IsPathRooted(reconciliation.ReportDirectory)
                ? reconciliation.ReportDirectory
                : Path.Combine(AppContext.BaseDirectory, reconciliation.ReportDirectory));
}
