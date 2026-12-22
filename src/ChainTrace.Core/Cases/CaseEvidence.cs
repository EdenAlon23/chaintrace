using ChainTrace.Core.Primitives;

namespace ChainTrace.Core.Cases;

/// <summary>
/// A pinned item: a frozen copy of what the investigator saw (canonical JSON) and its SHA-256.
/// Stored data for an address keeps growing as more is collected, so the copy, not a live query,
/// is what the report cites. Append-only, like notes.
/// </summary>
public sealed class CaseEvidence
{
    public const int MaxLabelLength = 200;

    private CaseEvidence()
    {
        Label = string.Empty;
        Content = ContentSha256 = [];
    }

    public Guid Id { get; private set; }
    public Guid CaseId { get; private set; }
    public EvidenceKind Kind { get; private set; }
    public Guid? TraceJobId { get; private set; }
    public long? AddressId { get; private set; }
    public long? TransactionId { get; private set; }
    public string Label { get; private set; }

    /// <summary>RFC 8785 canonical JSON of the item as pinned.</summary>
    public byte[] Content { get; private set; }

    public byte[] ContentSha256 { get; private set; }
    public Guid AddedBy { get; private set; }
    public DateTimeOffset AddedAt { get; private set; }

    public static CaseEvidence PinTrace(CaseFile parent, Guid traceJobId, string label, byte[] content, Guid addedBy, DateTimeOffset now) =>
        Create(parent, EvidenceKind.Trace, label, content, addedBy, now, e => e.TraceJobId = traceJobId);

    public static CaseEvidence PinAddress(CaseFile parent, long addressId, string label, byte[] content, Guid addedBy, DateTimeOffset now) =>
        Create(parent, EvidenceKind.Address, label, content, addedBy, now, e => e.AddressId = addressId);

    public static CaseEvidence PinTransaction(CaseFile parent, long transactionId, string label, byte[] content, Guid addedBy, DateTimeOffset now) =>
        Create(parent, EvidenceKind.Transaction, label, content, addedBy, now, e => e.TransactionId = transactionId);

    private static CaseEvidence Create(
        CaseFile parent, EvidenceKind kind, string label, byte[] content, Guid addedBy, DateTimeOffset now, Action<CaseEvidence> setReference)
    {
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(content);
        parent.EnsureOpen();
        var clean = TextRules.CleanSingleLine(label);
        if (clean.Length == 0 || clean.Length > MaxLabelLength)
        {
            throw new ArgumentException($"Label must be 1 to {MaxLabelLength} characters.", nameof(label));
        }

        if (content.Length == 0)
        {
            throw new ArgumentException("Evidence content is empty.", nameof(content));
        }

        var utc = now.ToUniversalTime();
        var evidence = new CaseEvidence
        {
            Id = Guid.CreateVersion7(utc),
            CaseId = parent.Id,
            Kind = kind,
            Label = clean,
            Content = content.ToArray(),
            ContentSha256 = Sha256Digest.Compute(content),
            AddedBy = addedBy,
            AddedAt = utc,
        };
        setReference(evidence);
        return evidence;
    }
}
