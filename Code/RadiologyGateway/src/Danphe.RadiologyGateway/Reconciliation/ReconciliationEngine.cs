namespace Danphe.RadiologyGateway.Reconciliation;

/// <summary>
/// Result of comparing the EMR index with the archive. Counts are exact; the lists are capped.
/// </summary>
/// <param name="IndexCount">Study UIDs the index holds.</param>
/// <param name="ArchiveCount">Study UIDs the archive reported.</param>
/// <param name="Matched">UIDs present on both sides.</param>
/// <param name="MissingInArchiveCount">Exact number indexed but not found in the archive.</param>
/// <param name="MissingInIndexCount">Exact number in the archive but not indexed.</param>
/// <param name="MissingInArchive">Indexed but not found in the archive, capped for the report.</param>
/// <param name="MissingInIndex">In the archive but not indexed, capped for the report.</param>
/// <param name="Truncated">True when either side stopped at its cap, so the comparison is partial.</param>
public sealed record ReconciliationResult(
    int IndexCount,
    int ArchiveCount,
    int Matched,
    int MissingInArchiveCount,
    int MissingInIndexCount,
    IReadOnlyList<string> MissingInArchive,
    IReadOnlyList<string> MissingInIndex,
    bool Truncated)
{
    /// <summary>True when both sides agree and neither sweep was cut short.</summary>
    public bool Clean => !Truncated && MissingInArchiveCount == 0 && MissingInIndexCount == 0;
}

/// <summary>Set comparison between the index and the archive. Pure, so it can be tested alone.</summary>
/// <remarks>
/// <para>
/// Both directions matter, and they mean different things:
/// </para>
/// <list type="bullet">
/// <item><description><b>Indexed, not archived</b> — the clinical problem. The EMR believes a study
/// exists; a radiologist will not find it. This is the signature of a dead-lettered forward or a
/// registration that outran delivery.</description></item>
/// <item><description><b>Archived, not indexed</b> — the integration problem. Images exist that no
/// order or report points at, usually a modality sending to the wrong AE title.</description></item>
/// </list>
/// <para>
/// Duplicate UIDs on either side are collapsed: a study has one UID, so a repeat is a logging fact,
/// not a difference.
/// </para>
/// </remarks>
public static class ReconciliationEngine
{
    /// <summary>Compares two UID sequences, reporting at most <paramref name="maxReported"/> per side.</summary>
    public static ReconciliationResult Compare(
        IEnumerable<string> indexUids,
        IEnumerable<string> archiveUids,
        int maxReported = 500,
        bool indexTruncated = false,
        bool archiveTruncated = false)
    {
        ArgumentNullException.ThrowIfNull(indexUids);
        ArgumentNullException.ThrowIfNull(archiveUids);

        var index = ToSet(indexUids);
        var archive = ToSet(archiveUids);
        int limit = Math.Max(1, maxReported);

        var missingInArchive = new List<string>();
        int missingInArchiveCount = 0;
        foreach (string uid in index)
        {
            if (!archive.Contains(uid))
            {
                missingInArchiveCount++;

                if (missingInArchive.Count < limit)
                {
                    missingInArchive.Add(uid);
                }
            }
        }

        var missingInIndex = new List<string>();
        int missingInIndexCount = 0;
        foreach (string uid in archive)
        {
            if (!index.Contains(uid))
            {
                missingInIndexCount++;

                if (missingInIndex.Count < limit)
                {
                    missingInIndex.Add(uid);
                }
            }
        }

        int matched = index.Count(archive.Contains);

        return new ReconciliationResult(
            index.Count,
            archive.Count,
            matched,
            missingInArchiveCount,
            missingInIndexCount,
            missingInArchive.OrderBy(uid => uid, StringComparer.Ordinal).ToList(),
            missingInIndex.OrderBy(uid => uid, StringComparer.Ordinal).ToList(),
            indexTruncated || archiveTruncated);
    }

    private static HashSet<string> ToSet(IEnumerable<string> values)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);

        foreach (string value in values)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                set.Add(value.Trim());
            }
        }

        return set;
    }
}
