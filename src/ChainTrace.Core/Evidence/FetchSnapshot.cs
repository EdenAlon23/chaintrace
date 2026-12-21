using ChainTrace.Core.Primitives;

namespace ChainTrace.Core.Evidence;

/// <summary>
/// One response received from a data source, kept byte for byte. Every graph edge points back to the
/// snapshot that proves it, so an investigator can show exactly what was received, when, and from where.
/// Immutable after creation.
/// </summary>
public sealed class FetchSnapshot
{
    private FetchSnapshot()
    {
        Source = Endpoint = RequestCanonical = CollectorVersion = string.Empty;
        ResponseRaw = RawSha256 = CanonicalSha256 = [];
    }

    public Guid Id { get; private set; }
    public string Source { get; private set; }
    public string Endpoint { get; private set; }

    /// <summary>The request in canonical form with secrets (API keys) removed.</summary>
    public string RequestCanonical { get; private set; }

    /// <summary>Exact bytes received. Not jsonb: jsonb reorders keys, which would break the hash.</summary>
    public byte[] ResponseRaw { get; private set; }

    public byte[] RawSha256 { get; private set; }

    /// <summary>Hash of the RFC 8785 canonical JSON of the response: identical data gives an identical hash.</summary>
    public byte[] CanonicalSha256 { get; private set; }

    public int HttpStatus { get; private set; }
    public DateTimeOffset FetchedAt { get; private set; }
    public string CollectorVersion { get; private set; }

    /// <summary>
    /// Creates a snapshot and refuses it if the claimed raw hash does not match the bytes.
    /// The check happens where the evidence enters the domain, not later.
    /// </summary>
    public static FetchSnapshot Create(
        Guid id,
        string source,
        string endpoint,
        string requestCanonical,
        byte[] responseRaw,
        byte[] rawSha256,
        byte[] canonicalSha256,
        int httpStatus,
        DateTimeOffset fetchedAt,
        string collectorVersion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(endpoint);
        ArgumentException.ThrowIfNullOrWhiteSpace(requestCanonical);
        ArgumentException.ThrowIfNullOrWhiteSpace(collectorVersion);
        ArgumentNullException.ThrowIfNull(responseRaw);
        ArgumentNullException.ThrowIfNull(rawSha256);
        ArgumentNullException.ThrowIfNull(canonicalSha256);

        if (!Sha256Digest.Matches(responseRaw, rawSha256))
        {
            throw new ArgumentException("rawSha256 does not match the SHA-256 of responseRaw.", nameof(rawSha256));
        }

        if (!Sha256Digest.IsValid(canonicalSha256))
        {
            throw new ArgumentException("canonicalSha256 must be 32 bytes.", nameof(canonicalSha256));
        }

        return new FetchSnapshot
        {
            Id = id,
            Source = source,
            Endpoint = endpoint,
            RequestCanonical = requestCanonical,
            ResponseRaw = responseRaw.ToArray(),
            RawSha256 = rawSha256.ToArray(),
            CanonicalSha256 = canonicalSha256.ToArray(),
            HttpStatus = httpStatus,
            FetchedAt = fetchedAt.ToUniversalTime(),
            CollectorVersion = collectorVersion,
        };
    }
}
