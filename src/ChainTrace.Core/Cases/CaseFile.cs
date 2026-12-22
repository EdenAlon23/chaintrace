using System.Globalization;

namespace ChainTrace.Core.Cases;

/// <summary>
/// An investigation. Notes and evidence attach to it and are never edited or removed, so the case
/// file shows exactly what was known and when.
/// </summary>
public sealed class CaseFile
{
    public const int MaxTitleLength = 200;
    public const int MaxDescriptionLength = 4000;

    /// <summary>The database checks the same shape: CT-2026-0001.</summary>
    public const string NumberSqlPattern = "^CT-[0-9]{4}-[0-9]{4,}$";

    private CaseFile()
    {
        Number = Title = Description = string.Empty;
    }

    public Guid Id { get; private set; }

    /// <summary>Human reference for paperwork, CT-year-sequence. The id stays the key.</summary>
    public string Number { get; private set; }

    public string Title { get; private set; }
    public string Description { get; private set; }
    public CaseStatus Status { get; private set; }
    public Guid CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>PostgreSQL's xmin. It changes on every update, so it is the version the client must send in If-Match.</summary>
    public uint Version { get; private set; }

    public static string FormatNumber(int year, long sequence)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(year, 1000);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(year, 9999);
        ArgumentOutOfRangeException.ThrowIfLessThan(sequence, 1);
        return string.Create(CultureInfo.InvariantCulture, $"CT-{year}-{sequence:D4}");
    }

    public static CaseFile Open(Guid createdBy, long sequence, string title, string? description, DateTimeOffset now)
    {
        var utc = now.ToUniversalTime();
        return new CaseFile
        {
            Id = Guid.CreateVersion7(utc),
            Number = FormatNumber(utc.Year, sequence),
            Title = CleanTitle(title),
            Description = CleanDescription(description),
            Status = CaseStatus.Open,
            CreatedBy = createdBy,
            CreatedAt = utc,
            UpdatedAt = utc,
        };
    }

    public void Update(string? title, string? description, CaseStatus? status, DateTimeOffset now)
    {
        if (title is not null)
        {
            Title = CleanTitle(title);
        }

        if (description is not null)
        {
            Description = CleanDescription(description);
        }

        if (status is { } newStatus)
        {
            if (!Enum.IsDefined(newStatus))
            {
                throw new ArgumentOutOfRangeException(nameof(status));
            }

            Status = newStatus;
        }

        UpdatedAt = now.ToUniversalTime();
    }

    /// <summary>A closed case is a finished record: reopen it first to add to it.</summary>
    public void EnsureOpen()
    {
        if (Status != CaseStatus.Open)
        {
            throw new CaseRuleException("The case is closed. Reopen it to add notes or evidence.");
        }
    }

    private static string CleanTitle(string title)
    {
        var clean = TextRules.CleanSingleLine(title);
        if (clean.Length == 0 || clean.Length > MaxTitleLength)
        {
            throw new ArgumentException($"Title must be 1 to {MaxTitleLength} characters.", nameof(title));
        }

        return clean;
    }

    private static string CleanDescription(string? description)
    {
        var clean = TextRules.CleanMultiline(description ?? string.Empty);
        if (clean.Length > MaxDescriptionLength)
        {
            throw new ArgumentException($"Description must be at most {MaxDescriptionLength} characters.", nameof(description));
        }

        return clean;
    }
}
