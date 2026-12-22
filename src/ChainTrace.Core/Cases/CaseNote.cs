namespace ChainTrace.Core.Cases;

/// <summary>
/// Append-only. A mistake is fixed by a new note that points at the one it corrects, so the case
/// history shows both what was written and what was later corrected. The database refuses updates
/// and deletes on this table.
/// </summary>
public sealed class CaseNote
{
    public const int MaxBodyLength = 10_000;

    private CaseNote()
    {
        Body = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid CaseId { get; private set; }
    public Guid AuthorId { get; private set; }
    public string Body { get; private set; }
    public Guid? CorrectsNoteId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static CaseNote Write(CaseFile parent, Guid authorId, string body, CaseNote? corrects, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(body);
        parent.EnsureOpen();
        if (corrects is not null && corrects.CaseId != parent.Id)
        {
            throw new CaseRuleException("A note can only correct a note of the same case.");
        }

        var clean = TextRules.CleanMultiline(body);
        if (clean.Length == 0 || clean.Length > MaxBodyLength)
        {
            throw new ArgumentException($"Note must be 1 to {MaxBodyLength} characters.", nameof(body));
        }

        var utc = now.ToUniversalTime();
        return new CaseNote
        {
            Id = Guid.CreateVersion7(utc),
            CaseId = parent.Id,
            AuthorId = authorId,
            Body = clean,
            CorrectsNoteId = corrects?.Id,
            CreatedAt = utc,
        };
    }
}
