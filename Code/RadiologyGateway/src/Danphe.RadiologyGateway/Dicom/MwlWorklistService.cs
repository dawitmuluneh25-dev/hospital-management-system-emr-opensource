using System.Globalization;
using Danphe.RadiologyGateway.Configuration;
using Danphe.RadiologyGateway.Emr;
using DanpheEMR.Contracts.Radiology;
using FellowOakDicom;
using FellowOakDicom.Network;
using Microsoft.Extensions.Options;

namespace Danphe.RadiologyGateway.Dicom;

/// <summary>
/// Counters and last-error state for the worklist listener, shared by the SCP and <c>/health</c>.
/// </summary>
/// <remarks>
/// A worklist that returns nothing looks identical to a worklist that is broken, so the counters
/// separate the two: <see cref="Queries"/> with <see cref="ItemsReturned"/> at zero means "no exams
/// booked", while <see cref="Failures"/> climbing means the EMR is unreachable or the flag is off.
/// </remarks>
public sealed class MwlState
{
    private long _queries;
    private long _itemsReturned;
    private long _failures;
    private long _unmappedSkipped;

    /// <summary>True while the listener holds its port.</summary>
    public bool Listening { get; internal set; }

    /// <summary>Port in use, for <c>/health</c>.</summary>
    public int Port { get; internal set; }

    /// <summary>AE title in use.</summary>
    public string? AeTitle { get; internal set; }

    /// <summary>Last failure, as text an operator can act on. Cleared on a successful query.</summary>
    public string? LastError { get; private set; }

    /// <summary>When the last C-FIND was answered (UTC).</summary>
    public DateTime? LastQueryUtc { get; private set; }

    /// <summary>Number of C-FIND requests answered.</summary>
    public long Queries => Interlocked.Read(ref _queries);

    /// <summary>Total items returned across all responses.</summary>
    public long ItemsReturned => Interlocked.Read(ref _itemsReturned);

    /// <summary>Requests that could not be answered because the EMR failed.</summary>
    public long Failures => Interlocked.Read(ref _failures);

    /// <summary>Orders skipped because their imaging type maps to no modality.</summary>
    public long UnmappedSkipped => Interlocked.Read(ref _unmappedSkipped);

    internal void RecordQuery(int items, int unmapped)
    {
        Interlocked.Increment(ref _queries);
        Interlocked.Add(ref _itemsReturned, items);
        Interlocked.Add(ref _unmappedSkipped, unmapped);
        LastQueryUtc = DateTime.UtcNow;
        LastError = null;
    }

    internal void RecordFailure(string reason)
    {
        Interlocked.Increment(ref _failures);
        LastQueryUtc = DateTime.UtcNow;
        LastError = reason;
    }
}

/// <summary>
/// Turns a DICOM worklist query into an EMR query and an EMR item into a DICOM dataset.
/// </summary>
/// <remarks>
/// <para>
/// This class holds every tag decision, which is why it exists separately from the SCP: the mapping
/// is the part that can be wrong in a way a scanner notices (a missing (0008,0060), a name in the
/// wrong component order, a date in the wrong format), and it is testable without a network.
/// </para>
/// <para>
/// Nothing here invents data. A field the EMR does not have is left out of the dataset rather than
/// written as an empty string, because an empty (0010,0030) is a claim that the birth date is blank,
/// while an absent one is the truth.
/// </para>
/// </remarks>
internal sealed class MwlWorklistService
{
    /// <summary>Priority values DICOM allows in (0040,1003).</summary>
    private static readonly string[] AllowedPriorities = { "STAT", "HIGH", "ROUTINE", "MEDIUM", "LOW" };

    private readonly EmrIntegrationClient _emr;
    private readonly IOptions<GatewayOptions> _options;
    private readonly MwlState _state;
    private readonly ILogger<MwlWorklistService> _logger;
    private readonly TimeProvider _clock;

    public MwlWorklistService(
        EmrIntegrationClient emr,
        IOptions<GatewayOptions> options,
        MwlState state,
        ILogger<MwlWorklistService> logger,
        TimeProvider clock)
    {
        _emr = emr;
        _options = options;
        _state = state;
        _logger = logger;
        _clock = clock;
    }

    /// <summary>
    /// Builds the EMR query a C-FIND identifier asks for, applying the configured default window when
    /// the caller supplied no scheduled date.
    /// </summary>
    /// <param name="request">The C-FIND request as received.</param>
    public WorklistQueryDto BuildQuery(DicomCFindRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        MwlOptions options = _options.Value.Mwl;
        DicomDataset identifier = request.Dataset ?? new DicomDataset();

        var query = new WorklistQueryDto
        {
            Take = options.MaxResults,
            Modality = ReadSingle(identifier, DicomTag.Modality),
            AccessionNumber = ReadSingle(identifier, DicomTag.AccessionNumber),
            PatientId = ReadSingle(identifier, DicomTag.PatientID)
        };

        // Date keys arrive either at the top level or inside the scheduled procedure step sequence,
        // depending on the modality's implementation. Both are legal; read whichever is present.
        DicomDataset sps = ReadSpsTemplate(identifier);
        DicomDateRange? range =
            ReadRange(identifier, DicomTag.ScheduledProcedureStepStartDate)
            ?? ReadRange(sps, DicomTag.ScheduledProcedureStepStartDate);

        DateTime today = _clock.GetLocalNow().Date;

        if (range is null)
        {
            query.FromDate = today.AddDays(-options.LookBackDays);
            query.ToDate = today.AddDays(options.LookAheadDays);
        }
        else
        {
            // A range with only one end supplied leaves the other at DateTime.MinValue; treat that as
            // "unspecified" rather than as a genuinely very old schedule.
            query.FromDate = range.Minimum == DateTime.MinValue ? today : range.Minimum.Date;
            query.ToDate = range.Maximum == DateTime.MinValue
                ? query.FromDate.Value.AddDays(options.LookAheadDays)
                : range.Maximum.Date;

            if (query.ToDate < query.FromDate)
            {
                query.ToDate = query.FromDate;
            }
        }

        return query;
    }

    /// <summary>
    /// Reads the station AE title a caller filtered on, if any. Null means "no station filter".
    /// </summary>
    /// <param name="request">The C-FIND request as received.</param>
    public static string? ReadRequestedStation(DicomCFindRequest request)
    {
        DicomDataset identifier = request.Dataset ?? new DicomDataset();
        DicomDataset sps = ReadSpsTemplate(identifier);

        return ReadSingle(identifier, DicomTag.ScheduledStationAETitle)
               ?? ReadSingle(sps, DicomTag.ScheduledStationAETitle);
    }

    /// <summary>
    /// Asks the EMR for the worklist items this request matches. Failures are recorded on the state and
    /// rethrown: the SCP has to answer a failure status rather than an empty list, because an empty list
    /// means "nothing is booked" and a technologist would act on it.
    /// </summary>
    /// <param name="query">Query built by <see cref="BuildQuery"/>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    internal async Task<WorklistResultDto> FetchAsync(WorklistQueryDto query, CancellationToken cancellationToken)
    {
        try
        {
            WorklistResultDto result = await _emr.ListWorklistAsync(query, cancellationToken).ConfigureAwait(false);

            if (result.Truncated)
            {
                // Worth a warning: the schedule is longer than one response can carry, so the caller is
                // seeing a prefix and nobody would otherwise know.
                _logger.LogWarning(
                    "Worklist for modality {Modality} {From:yyyy-MM-dd}..{To:yyyy-MM-dd} was truncated by the EMR's row cap.",
                    query.Modality,
                    query.FromDate,
                    query.ToDate);
            }

            return result;
        }
        catch (Exception ex) when (ex is EmrIntegrationException or HttpRequestException or TaskCanceledException)
        {
            _state.RecordFailure(ex.Message);
            throw;
        }
    }

    /// <summary>
    /// Builds the C-FIND response dataset for one scheduled step.
    /// </summary>
    /// <param name="item">Item as the EMR returned it.</param>
    /// <param name="modality">Modality after site overrides; never null here.</param>
    /// <param name="stationAe">Scheduled station AE title to report.</param>
    /// <param name="stationName">Scheduled station name to report.</param>
    public DicomDataset ToDataset(WorklistItemDto item, string modality, string stationAe, string stationName)
    {
        ArgumentNullException.ThrowIfNull(item);

        var dataset = new DicomDataset();

        AddIfPresent(dataset, DicomTag.AccessionNumber, item.AccessionNumber, 16);
        AddIfPresent(dataset, DicomTag.Modality, modality, 16);
        AddIfPresent(dataset, DicomTag.PatientID, item.PatientId, 64);
        AddIfPresent(dataset, DicomTag.PatientName, item.PatientName, 64);
        AddIfPresent(dataset, DicomTag.PatientBirthDate, item.BirthDate, 8);
        AddIfPresent(dataset, DicomTag.PatientSex, item.Sex, 16);
        AddIfPresent(dataset, DicomTag.ReferringPhysicianName, item.ReferringPhysicianName, 64);
        AddIfPresent(dataset, DicomTag.RequestingPhysician, item.ReferringPhysicianName, 64);
        AddIfPresent(dataset, DicomTag.RequestedProcedureDescription, item.RequestedProcedureDescription, 64);
        AddIfPresent(dataset, DicomTag.RequestedProcedureID, item.RequestedProcedureId, 16);
        AddIfPresent(dataset, DicomTag.AdmissionID, item.AdmissionId, 16);

        string priority = NormalisePriority(item.Priority);
        AddIfPresent(dataset, DicomTag.RequestedProcedurePriority, priority, 16);

        var step = new DicomDataset();
        step.AddOrUpdate(DicomTag.ScheduledStationAETitle, Clip(stationAe, 16));
        step.AddOrUpdate(
            DicomTag.ScheduledProcedureStepStartDate,
            item.ScheduledStart.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
        step.AddOrUpdate(
            DicomTag.ScheduledProcedureStepStartTime,
            item.ScheduledStart.ToString("HHmmss", CultureInfo.InvariantCulture));
        step.AddOrUpdate(DicomTag.ScheduledProcedureStepStatus, "SCHEDULED");
        step.AddOrUpdate(DicomTag.ScheduledStationName, Clip(stationName, 16));

        AddIfPresent(step, DicomTag.ScheduledProcedureStepDescription, item.RequestedProcedureDescription, 64);
        AddIfPresent(step, DicomTag.ScheduledProcedureStepID, item.ScheduledProcedureStepId, 16);
        AddIfPresent(step, DicomTag.ScheduledProcedureStepLocation, item.Location, 16);

        if (!string.IsNullOrWhiteSpace(item.ProcedureCode))
        {
            // (0040,0008): the local procedure code, so a modality can pick its protocol without
            // matching on free text. 'L' is DICOM's designator for a locally defined coding scheme.
            var protocol = new DicomDataset
            {
                { DicomTag.CodeValue, Clip(item.ProcedureCode!.Trim(), 16)! },
                { DicomTag.CodingSchemeDesignator, "L" }
            };

            AddIfPresent(protocol, DicomTag.CodeMeaning, item.RequestedProcedureDescription, 64);
            step.AddOrUpdate(new DicomSequence(DicomTag.ScheduledProtocolCodeSequence, protocol));
        }

        dataset.AddOrUpdate(new DicomSequence(DicomTag.ScheduledProcedureStepSequence, step));

        return dataset;
    }

    /// <summary>Trims a value to a VR length and returns null when it is empty.</summary>
    private static string? Clip(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        string trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed.Substring(0, maxLength);
    }

    private static void AddIfPresent(DicomDataset dataset, DicomTag tag, string? value, int maxLength)
    {
        string? clipped = Clip(value, maxLength);
        if (clipped != null)
        {
            dataset.AddOrUpdate(tag, clipped);
        }
    }

    private static string? ReadSingle(DicomDataset? dataset, DicomTag tag)
    {
        if (dataset is null || !dataset.TryGetSingleValue(tag, out string? value))
        {
            return null;
        }

        // A '*' or '?' in a query key is a wildcard, which this gateway does not implement: treating it
        // as a literal would silently return nothing for a query the caller thought was a pattern.
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        string trimmed = value.Trim();
        return trimmed.IndexOfAny(new[] { '*', '?' }) >= 0 ? null : trimmed;
    }

    private static DicomDateRange? ReadRange(DicomDataset? dataset, DicomTag tag)
    {
        if (dataset is null || !dataset.TryGetSingleValue(tag, out DicomDateRange? range))
        {
            return null;
        }

        return range;
    }

    private static DicomDataset ReadSpsTemplate(DicomDataset identifier)
    {
        if (identifier.TryGetSequence(DicomTag.ScheduledProcedureStepSequence, out DicomSequence? sequence)
            && sequence.Items.Count > 0)
        {
            return sequence.Items[0];
        }

        return new DicomDataset();
    }

    /// <summary>Keeps (0040,1003) inside the values DICOM defines, defaulting to ROUTINE.</summary>
    private static string NormalisePriority(string? priority)
    {
        if (string.IsNullOrWhiteSpace(priority))
        {
            return "ROUTINE";
        }

        string value = priority.Trim().ToUpperInvariant();
        return AllowedPriorities.Contains(value, StringComparer.Ordinal) ? value : "ROUTINE";
    }
}
