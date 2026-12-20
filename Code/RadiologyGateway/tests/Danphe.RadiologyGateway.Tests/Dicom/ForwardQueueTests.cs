using Danphe.RadiologyGateway.Configuration;
using Danphe.RadiologyGateway.Dicom;
using Microsoft.Extensions.Options;
using Xunit;

namespace Danphe.RadiologyGateway.Tests.Dicom;

/// <summary>
/// The outbound queue is the thing that makes "the archive was down" survivable, so its state
/// transitions are tested directly rather than only through a live association.
/// </summary>
public sealed class ForwardQueueTests : IDisposable
{
    private readonly string _storage = Path.Combine(Path.GetTempPath(), "rig-q-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_storage))
            {
                Directory.Delete(_storage, recursive: true);
            }
        }
        catch (IOException)
        {
            // A leftover temp directory is not a test failure.
        }
    }

    [Fact]
    public void Enqueue_CreatesOnePendingItemUnderTheStagingRoot()
    {
        DicomForwardQueue queue = NewQueue(out DicomInbox inbox);
        string instance = StagedInstance(inbox);

        queue.Enqueue(instance);

        ForwardItem item = Assert.Single(queue.EnumerateDue(DateTime.UtcNow));
        Assert.Equal(instance, item.InstancePath);
        Assert.Equal(0, item.Attempts);
        Assert.Equal(ForwardState.Pending, item.State);
        Assert.Equal(1, queue.PendingCount());
    }

    [Fact]
    public void RecordFailure_IncrementsAttemptsAndHoldsTheItemUntilItsNextAttempt()
    {
        DicomForwardQueue queue = NewQueue(out DicomInbox inbox);
        string instance = StagedInstance(inbox);
        queue.Enqueue(instance);

        ForwardItem due = Assert.Single(queue.EnumerateDue(DateTime.UtcNow));
        ForwardItem afterFailure = queue.RecordFailure(due, "archive refused", TimeSpan.FromHours(1));

        Assert.Equal(1, afterFailure.Attempts);
        Assert.Equal("archive refused", afterFailure.LastError);

        // Still owed, but not due: the whole point of backoff is that it stops being retried now.
        Assert.Empty(queue.EnumerateDue(DateTime.UtcNow));
        Assert.Equal(1, queue.PendingCount());
    }

    [Fact]
    public void Backoff_GrowsExponentiallyAndStopsAtTheCeiling()
    {
        var options = new GatewayOptions();
        options.Pacs.BaseRetrySeconds = 30;
        options.Pacs.MaxRetrySeconds = 240;

        Assert.Equal(TimeSpan.FromSeconds(30), options.Pacs.RetryDelay(1));
        Assert.Equal(TimeSpan.FromSeconds(60), options.Pacs.RetryDelay(2));
        Assert.Equal(TimeSpan.FromSeconds(120), options.Pacs.RetryDelay(3));
        Assert.Equal(TimeSpan.FromSeconds(240), options.Pacs.RetryDelay(4));
        Assert.Equal(TimeSpan.FromSeconds(240), options.Pacs.RetryDelay(50));
    }

    [Fact]
    public void Complete_RemovesTheItemFromTheQueue()
    {
        DicomForwardQueue queue = NewQueue(out DicomInbox inbox);
        queue.Enqueue(StagedInstance(inbox));

        ForwardItem due = Assert.Single(queue.EnumerateDue(DateTime.UtcNow));
        queue.Complete(due);

        Assert.Equal(0, queue.PendingCount());
        Assert.Empty(queue.EnumerateDue(DateTime.UtcNow));
    }

    [Fact]
    public void DeadLetter_KeepsThePixelsAndStopsRetrying()
    {
        DicomForwardQueue queue = NewQueue(out DicomInbox inbox);
        string instance = StagedInstance(inbox);
        queue.Enqueue(instance);

        ForwardItem due = Assert.Single(queue.EnumerateDue(DateTime.UtcNow));
        queue.DeadLetter(due, "gave up");

        Assert.Equal(0, queue.PendingCount());
        Assert.Equal(1, queue.DeadLetterCount());
        Assert.Empty(queue.EnumerateDue(DateTime.UtcNow));

        // The evidence survives: a dead letter is a re-queue task, not a restore from backup.
        Assert.True(File.Exists(instance));
    }

    [Fact]
    public void MissingInstance_IsDeadLetteredInsteadOfRetriedForever()
    {
        DicomForwardQueue queue = NewQueue(out DicomInbox inbox);
        string instance = StagedInstance(inbox);
        queue.Enqueue(instance);
        File.Delete(instance);

        Assert.Empty(queue.EnumerateDue(DateTime.UtcNow));
        Assert.Equal(0, queue.PendingCount());
        Assert.Equal(1, queue.DeadLetterCount());
    }

    [Fact]
    public void Requeue_PutsADeadLetterBackWithAFreshAttemptCount()
    {
        DicomForwardQueue queue = NewQueue(out DicomInbox inbox);
        string instance = StagedInstance(inbox);
        queue.Enqueue(instance);

        ForwardItem due = Assert.Single(queue.EnumerateDue(DateTime.UtcNow));
        queue.RecordFailure(due, "archive down", TimeSpan.Zero);
        ForwardItem second = Assert.Single(queue.EnumerateDue(DateTime.UtcNow));
        queue.DeadLetter(second, "gave up");

        DeadLetterItem dead = Assert.Single(queue.EnumerateDeadLetters());
        Assert.True(queue.Requeue(dead.SidecarPath));

        // Attempts reset: an operator re-queues after a fix, and resuming at 9 of 10 would dead-letter
        // the study again within minutes of that fix.
        ForwardItem requeued = Assert.Single(queue.EnumerateDue(DateTime.UtcNow));
        Assert.Equal(0, requeued.Attempts);
        Assert.Equal(0, queue.DeadLetterCount());
        Assert.Equal(1, queue.PendingCount());
    }

    [Fact]
    public void Requeue_RefusesADeadLetterWhosePixelsAreGone()
    {
        DicomForwardQueue queue = NewQueue(out DicomInbox inbox);
        string instance = StagedInstance(inbox);
        queue.Enqueue(instance);

        ForwardItem due = Assert.Single(queue.EnumerateDue(DateTime.UtcNow));
        queue.DeadLetter(due, "gave up");
        DeadLetterItem dead = Assert.Single(queue.EnumerateDeadLetters());
        File.Delete(instance);

        // Re-queuing would only fail again and hide the fact that the study is unrecoverable locally.
        Assert.False(queue.Requeue(dead.SidecarPath));
        Assert.Equal(0, queue.PendingCount());
        Assert.Equal(1, queue.DeadLetterCount());
    }

    [Fact]
    public void Requeue_RefusesAPathOutsideTheStagingRoot()
    {
        DicomForwardQueue queue = NewQueue(out DicomInbox inbox);
        queue.Enqueue(StagedInstance(inbox));

        string outside = Path.Combine(Path.GetTempPath(), "not-a-sidecar.forward.dead.json");
        File.WriteAllText(outside, "{}");

        try
        {
            // The path arrives in a request body; it must never become a write primitive.
            Assert.False(queue.Requeue(outside));
        }
        finally
        {
            File.Delete(outside);
        }
    }

    [Fact]
    public void QueueStateSurvivesANewInstance()
    {
        DicomForwardQueue first = NewQueue(out DicomInbox inbox);
        first.Enqueue(StagedInstance(inbox));

        var options = new GatewayOptions();
        options.Dicom.StorageDirectory = _storage;

        // A restarted process rebuilds the queue from the directory it left behind.
        var restarted = new DicomForwardQueue(Options.Create(options), TimeProvider.System);

        ForwardItem item = Assert.Single(restarted.EnumerateDue(DateTime.UtcNow));
        Assert.EndsWith(".dcm", item.InstancePath);
    }

    private DicomForwardQueue NewQueue(out DicomInbox inbox)
    {
        var options = new GatewayOptions();
        options.Dicom.StorageDirectory = _storage;
        IOptions<GatewayOptions> wrapped = Options.Create(options);

        inbox = new DicomInbox(wrapped);
        return new DicomForwardQueue(wrapped, TimeProvider.System);
    }

    private static string StagedInstance(DicomInbox inbox)
    {
        string directory = Path.Combine(inbox.Root, "1.2.3", "1.2.3.4");
        Directory.CreateDirectory(directory);

        string path = Path.Combine(directory, "1.2.3.4.5.dcm");
        File.WriteAllBytes(path, new byte[] { 0, 1, 2, 3 });
        return path;
    }
}
