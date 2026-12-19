using System.Text.Json;
using Danphe.RadiologyGateway.Configuration;
using Microsoft.Extensions.Options;

namespace Danphe.RadiologyGateway.Dicom;

/// <summary>Lifecycle of one queued instance.</summary>
public enum ForwardState
{
    /// <summary>Waiting for its next attempt.</summary>
    Pending = 0,

    /// <summary>Exhausted its attempts; needs an operator, not another retry.</summary>
    DeadLettered = 1
}

/// <summary>One queued instance and its delivery state, read back from its sidecar.</summary>
/// <param name="SidecarPath">Absolute path of the state file.</param>
/// <param name="InstancePath">Absolute path of the staged <c>.dcm</c>.</param>
/// <param name="Attempts">Failed attempts so far.</param>
/// <param name="NextAttemptUtc">Earliest time the next attempt may run.</param>
/// <param name="LastError">Last failure, for the operator.</param>
/// <param name="State">Pending or dead-lettered.</param>
public sealed record ForwardItem(
    string SidecarPath,
    string InstancePath,
    int Attempts,
    DateTime NextAttemptUtc,
    string? LastError,
    ForwardState State);

/// <summary>Counters for outbound delivery, surfaced on <c>/health</c> and <c>/metrics</c>.</summary>
public sealed class DicomForwardState
{
    private long _sent;
    private long _failures;
    private long _deadLettered;

    /// <summary>Instances the archive acknowledged with Success.</summary>
    public long Sent => Interlocked.Read(ref _sent);

    /// <summary>Individual delivery attempts that failed and were rescheduled.</summary>
    public long Failures => Interlocked.Read(ref _failures);

    /// <summary>Instances that gave up and need an operator.</summary>
    public long DeadLettered => Interlocked.Read(ref _deadLettered);

    /// <summary>True once the outbound worker is running with valid configuration.</summary>
    public bool Running { get; set; }

    /// <summary>Archive endpoint the worker is pointed at, for the operator's benefit.</summary>
    public string Target { get; set; } = string.Empty;

    /// <summary>Most recent delivery failure.</summary>
    public string? LastError { get; set; }

    /// <summary>UTC time of the most recent acknowledged delivery.</summary>
    public DateTime? LastSuccessUtc { get; set; }

    internal void RecordSent() => Interlocked.Increment(ref _sent);

    internal void RecordFailure(string reason)
    {
        Interlocked.Increment(ref _failures);
        LastError = reason;
    }

    internal void RecordDeadLetter(string reason)
    {
        Interlocked.Increment(ref _deadLettered);
        LastError = reason;
    }
}

/// <summary>
/// Durable outbound queue: one sidecar per staged instance, written before the instance is
/// acknowledged to the modality, so a crash between staging and delivery leaves a queued item
/// rather than an orphan nobody forwards.
/// </summary>
/// <remarks>
/// <para>
/// File-based on purpose. The queue lives beside the pixels it describes, so a backup of the staging
/// directory is a backup of the queue too, and there is no second datastore to keep consistent with
/// the first. It also means a failed delivery survives a service restart, which is the whole point
/// of an outbox.
/// </para>
/// <para>
/// One file per instance is chatty at high volume. That is accepted here because Phase 2 volumes are
/// a handful of studies an hour, and because the honest alternative — a database queue — adds a
/// distributor and a transaction boundary to a process that currently has neither.
/// </para>
/// </remarks>
public sealed class DicomForwardQueue
{
    private const string DeadSuffix = ".forward.dead.json";
    private const string PendingSuffix = ".forward.pending.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = null
    };

    private readonly string _root;
    private readonly TimeProvider _clock;

    /// <summary>
    /// Creates the queue inside the staging root, so it travels with the inbox: a backup of the
    /// directory is a backup of the queue.
    /// </summary>
    public DicomForwardQueue(IOptions<GatewayOptions> options, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(clock);

        _root = DicomInbox.ResolveRoot(options.Value.Dicom.StorageDirectory);
        _clock = clock;
    }

    /// <summary>Root directory the queue scans.</summary>
    public string Root => _root;

    /// <summary>
    /// Records the intent to archive <paramref name="instancePath"/>. Called in the same step that
    /// stages the instance, before the modality is told Success.
    /// </summary>
    public void Enqueue(string instancePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(instancePath);

        string sidecar = SidecarFor(instancePath);
        var entry = new Sidecar
        {
            InstancePath = instancePath,
            Attempts = 0,
            NextAttemptUtc = _clock.GetUtcNow().UtcDateTime,
            State = ForwardState.Pending
        };

        // Write-then-rename: a half-written sidecar would be read as a queued item with no payload.
        string temp = sidecar + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(entry, JsonOptions));
        if (File.Exists(sidecar))
        {
            File.Delete(sidecar);
        }

        File.Move(temp, sidecar);
    }

    /// <summary>Enumerates pending items whose next attempt is due, oldest first.</summary>
    public IReadOnlyList<ForwardItem> EnumerateDue(DateTime utcNow)
    {
        var due = new List<ForwardItem>();

        if (!Directory.Exists(_root))
        {
            return due;
        }

        foreach (string sidecarPath in Directory.EnumerateFiles(_root, "*" + PendingSuffix, SearchOption.AllDirectories))
        {
            Sidecar? entry = Read(sidecarPath);
            if (entry is null || entry.State != ForwardState.Pending)
            {
                continue;
            }

            if (entry.InstancePath is not { Length: > 0 } || !File.Exists(entry.InstancePath))
            {
                // The pixels are gone; retrying cannot succeed. Mark it so it stops being scanned.
                DeadLetterFile(sidecarPath, entry, "Staged instance is missing.");
                continue;
            }

            if (entry.NextAttemptUtc > utcNow)
            {
                continue;
            }

            due.Add(new ForwardItem(
                sidecarPath,
                entry.InstancePath,
                entry.Attempts,
                entry.NextAttemptUtc,
                entry.LastError,
                entry.State));
        }

        return due
            .OrderBy(item => item.NextAttemptUtc)
            .ThenBy(item => item.InstancePath, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>Number of pending items, regardless of when they are next due.</summary>
    public int PendingCount()
    {
        if (!Directory.Exists(_root))
        {
            return 0;
        }

        int count = 0;
        foreach (string sidecarPath in Directory.EnumerateFiles(_root, "*" + PendingSuffix, SearchOption.AllDirectories))
        {
            if (Read(sidecarPath) is { State: ForwardState.Pending })
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Number of dead-lettered items awaiting an operator.</summary>
    public int DeadLetterCount()
    {
        if (!Directory.Exists(_root))
        {
            return 0;
        }

        return Directory.EnumerateFiles(_root, "*" + DeadSuffix, SearchOption.AllDirectories).Count();
    }

    /// <summary>Drops the sidecar once the archive has acknowledged the instance.</summary>
    public void Complete(ForwardItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (File.Exists(item.SidecarPath))
        {
            File.Delete(item.SidecarPath);
        }
    }

    /// <summary>Records a failed attempt and schedules the next one with capped exponential backoff.</summary>
    public ForwardItem RecordFailure(ForwardItem item, string error, TimeSpan delay)
    {
        ArgumentNullException.ThrowIfNull(item);

        DateTime next = _clock.GetUtcNow().UtcDateTime.Add(delay);
        var entry = new Sidecar
        {
            InstancePath = item.InstancePath,
            Attempts = item.Attempts + 1,
            NextAttemptUtc = next,
            LastError = Truncate(error, 1000),
            State = ForwardState.Pending
        };

        Write(item.SidecarPath, entry);

        return item with { Attempts = entry.Attempts, NextAttemptUtc = next, LastError = entry.LastError };
    }

    /// <summary>Stops retrying: the instance keeps its pixels and a dead-letter marker for the operator.</summary>
    public void DeadLetter(ForwardItem item, string error)
    {
        ArgumentNullException.ThrowIfNull(item);

        var entry = new Sidecar
        {
            InstancePath = item.InstancePath,
            Attempts = item.Attempts + 1,
            NextAttemptUtc = _clock.GetUtcNow().UtcDateTime,
            LastError = Truncate(error, 1000),
            State = ForwardState.DeadLettered
        };

        DeadLetterFile(item.SidecarPath, entry, error);
    }

    private void DeadLetterFile(string sidecarPath, Sidecar entry, string error)
    {
        entry.LastError = Truncate(error, 1000);
        entry.State = ForwardState.DeadLettered;

        string deadPath = sidecarPath.EndsWith(PendingSuffix, StringComparison.OrdinalIgnoreCase)
            ? sidecarPath[..^PendingSuffix.Length] + DeadSuffix
            : sidecarPath + DeadSuffix;

        Write(deadPath, entry);

        if (File.Exists(sidecarPath))
        {
            File.Delete(sidecarPath);
        }
    }

    private static void Write(string path, Sidecar entry)
    {
        string temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(entry, JsonOptions));
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        File.Move(temp, path);
    }

    private static Sidecar? Read(string sidecarPath)
    {
        try
        {
            return JsonSerializer.Deserialize<Sidecar>(File.ReadAllText(sidecarPath), JsonOptions);
        }
        catch (IOException)
        {
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string SidecarFor(string instancePath) => instancePath + PendingSuffix;

    private static string Truncate(string value, int max)
        => string.IsNullOrEmpty(value) || value.Length <= max ? value : value[..max];

    private sealed class Sidecar
    {
        public string InstancePath { get; set; } = string.Empty;

        public int Attempts { get; set; }

        public DateTime NextAttemptUtc { get; set; }

        public string? LastError { get; set; }

        public ForwardState State { get; set; }
    }
}
