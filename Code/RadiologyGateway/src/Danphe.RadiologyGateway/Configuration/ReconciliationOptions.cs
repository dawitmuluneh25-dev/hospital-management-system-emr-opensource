namespace Danphe.RadiologyGateway.Configuration;

/// <summary>
/// Index-versus-archive reconciliation (<c>Gateway:Reconciliation</c>). Disabled by default: it opens
/// a C-FIND association to the archive, which is a network behaviour nobody asked for until they do.
/// </summary>
/// <remarks>
/// This pass only reports. It never deletes, re-sends or re-registers anything, because every
/// difference it can find has two plausible explanations — a study genuinely missing, or a query
/// that did not match — and guessing between them is how a reconciliation job becomes an outage.
/// </remarks>
public sealed class ReconciliationOptions
{
    /// <summary>Enables the periodic pass. Default false.</summary>
    public bool Enabled { get; set; }

    /// <summary>Minutes between passes. Daily by default; a sweep is cheap but not free.</summary>
    public int IntervalMinutes { get; set; } = 1440;

    /// <summary>Index page size while paging through <c>RAD_INT_Study</c>.</summary>
    public int PageSize { get; set; } = 200;

    /// <summary>Hard stop on index rows, so a runaway table cannot hold the sweep open indefinitely.</summary>
    public int MaxIndexRows { get; set; } = 100000;

    /// <summary>Hard stop on archive results, for the same reason.</summary>
    public int MaxArchiveStudies { get; set; } = 100000;

    /// <summary>Differences written into the report; the counts are always exact.</summary>
    public int MaxReportedDifferences { get; set; } = 500;

    /// <summary>Directory for the JSON reports, relative to the application directory.</summary>
    public string ReportDirectory { get; set; } = "Logs/reconciliation";

    /// <summary>Returns human-readable problems; empty means the pass may run.</summary>
    public IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();

        if (!Enabled)
        {
            return problems;
        }

        if (IntervalMinutes is < 5 or > 43200)
        {
            problems.Add(FormattableString.Invariant(
                $"Gateway:Reconciliation:IntervalMinutes must be between 5 and 43200 (found {IntervalMinutes})."));
        }

        if (PageSize is < 1 or > 500)
        {
            problems.Add(FormattableString.Invariant(
                $"Gateway:Reconciliation:PageSize must be between 1 and 500 (found {PageSize})."));
        }

        if (MaxIndexRows < 1 || MaxArchiveStudies < 1 || MaxReportedDifferences < 1)
        {
            problems.Add("Gateway:Reconciliation:MaxIndexRows, MaxArchiveStudies and MaxReportedDifferences must be positive.");
        }

        if (string.IsNullOrWhiteSpace(ReportDirectory))
        {
            problems.Add("Gateway:Reconciliation:ReportDirectory is required when reconciliation is enabled.");
        }

        return problems;
    }
}
