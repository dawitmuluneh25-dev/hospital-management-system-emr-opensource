using Danphe.RadiologyGateway.Reconciliation;
using Xunit;

namespace Danphe.RadiologyGateway.Tests.Reconciliation;

/// <summary>
/// The comparison is pure, so its edges are tested without a network or a database: what a difference
/// means depends entirely on which side is missing the study.
/// </summary>
public sealed class ReconciliationEngineTests
{
    [Fact]
    public void IdenticalSides_AreClean()
    {
        ReconciliationResult result = ReconciliationEngine.Compare(
            new[] { "1.2.1", "1.2.2" },
            new[] { "1.2.1", "1.2.2" });

        Assert.True(result.Clean);
        Assert.Equal(2, result.Matched);
        Assert.Empty(result.MissingInArchive);
        Assert.Empty(result.MissingInIndex);
    }

    [Fact]
    public void IndexedButNotArchived_IsReportedOnTheClinicalSide()
    {
        ReconciliationResult result = ReconciliationEngine.Compare(
            new[] { "1.2.1", "1.2.3" },
            new[] { "1.2.1" });

        // The EMR believes the study exists and a radiologist cannot open it: this is the one that
        // pages someone.
        Assert.False(result.Clean);
        Assert.Equal(new[] { "1.2.3" }, result.MissingInArchive);
        Assert.Empty(result.MissingInIndex);
    }

    [Fact]
    public void ArchivedButNotIndexed_IsReportedOnTheIntegrationSide()
    {
        ReconciliationResult result = ReconciliationEngine.Compare(
            new[] { "1.2.1" },
            new[] { "1.2.1", "9.9.9" });

        Assert.False(result.Clean);
        Assert.Empty(result.MissingInArchive);
        Assert.Equal(new[] { "9.9.9" }, result.MissingInIndex);
    }

    [Fact]
    public void DuplicatesAndBlanks_DoNotCreatePhantomDifferences()
    {
        ReconciliationResult result = ReconciliationEngine.Compare(
            new[] { "1.2.1", "1.2.1", "  ", null! },
            new[] { "1.2.1", "1.2.1" });

        Assert.True(result.Clean);
        Assert.Equal(1, result.IndexCount);
        Assert.Equal(1, result.ArchiveCount);
        Assert.Equal(1, result.Matched);
    }

    [Fact]
    public void ReportedListsAreCapped_ButCountsStayExact()
    {
        string[] index = Enumerable.Range(1, 50).Select(i => "1.2." + i).ToArray();

        ReconciliationResult result = ReconciliationEngine.Compare(index, Array.Empty<string>(), maxReported: 10);

        // The count is what an operator acts on; the list is what a report can afford to print.
        Assert.Equal(50, result.MissingInArchiveCount);
        Assert.Equal(10, result.MissingInArchive.Count);
        Assert.Equal(50, result.IndexCount);
        Assert.False(result.Clean);
    }

    [Fact]
    public void TruncatedSweep_IsNeverReportedAsClean()
    {
        ReconciliationResult result = ReconciliationEngine.Compare(
            new[] { "1.2.1" },
            new[] { "1.2.1" },
            archiveTruncated: true);

        // Identical sets, but a cut-short archive sweep is not evidence of agreement.
        Assert.False(result.Clean);
        Assert.True(result.Truncated);
    }
}
