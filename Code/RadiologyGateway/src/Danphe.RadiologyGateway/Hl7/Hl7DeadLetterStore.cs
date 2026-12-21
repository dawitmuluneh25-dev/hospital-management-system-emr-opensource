using System.Security.Cryptography;
using System.Text;
using Danphe.RadiologyGateway.Configuration;
using Microsoft.Extensions.Options;

namespace Danphe.RadiologyGateway.Hl7;

/// <summary>
/// Keeps refused messages on disk so an operator can replay one instead of only reading about it.
/// </summary>
/// <remarks>
/// <para>
/// Files are named by the SHA-256 of their content. That is not decoration: a sender that retries a message
/// this gateway keeps refusing would otherwise leave one copy per attempt, and the queue an operator opens
/// would be thirty identical lines. Content addressing makes the same message the same file, so the EMR's
/// idempotency check collapses them into one row.
/// </para>
/// <para>
/// The body stays on disk and only its relative path is passed to the EMR, because a refused HL7 message
/// carries full demographics and the integration tables hold references, not payloads.
/// </para>
/// </remarks>
public sealed class Hl7DeadLetterStore
{
    /// <summary>Subdirectory of the HL7 storage root.</summary>
    public const string FolderName = "deadletter";

    private readonly IOptions<GatewayOptions> _options;

    public Hl7DeadLetterStore(IOptions<GatewayOptions> options)
    {
        _options = options;
    }

    /// <summary>Absolute directory holding parked messages.</summary>
    public string Root => Path.Combine(_options.Value.Hl7.StorageDirectory, FolderName);

    /// <summary>
    /// Writes <paramref name="raw"/> if it is not already there and returns the reference to store.
    /// </summary>
    public async Task<string> ParkAsync(string raw, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(raw);

        Directory.CreateDirectory(Root);

        string reference = FolderName + "/" + Hash(raw) + ".hl7";
        string path = Resolve(reference);

        if (!File.Exists(path))
        {
            await File.WriteAllTextAsync(path, raw, new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
        }

        return reference;
    }

    /// <summary>Reads a parked message, or null when the reference no longer exists.</summary>
    public async Task<string?> ReadAsync(string? payloadRef, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(payloadRef))
        {
            return null;
        }

        string path = Resolve(payloadRef);
        if (!File.Exists(path))
        {
            return null;
        }

        return await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Maps a reference back to an absolute path, refusing anything that would escape the dead-letter
    /// directory. The reference comes from a database row, and a path that climbs out of its folder is how
    /// a replay becomes an arbitrary file read.
    /// </summary>
    private string Resolve(string payloadRef)
    {
        string candidate = Path.GetFullPath(Path.Combine(_options.Value.Hl7.StorageDirectory, payloadRef));
        string root = Path.GetFullPath(_options.Value.Hl7.StorageDirectory) + Path.DirectorySeparatorChar;

        if (!candidate.StartsWith(root, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Dead-letter reference resolves outside the storage root: " + payloadRef);
        }

        return candidate;
    }

    /// <summary>Lower-case hex SHA-256 of the message, used as the file name.</summary>
    private static string Hash(string raw)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw))).ToLowerInvariant();
}
