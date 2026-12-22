using System.ComponentModel.DataAnnotations;
using ChainTrace.Core.Abstractions;
using ChainTrace.Core.Cases;
using ChainTrace.Core.Primitives;

namespace ChainTrace.Api.Contracts;

/// <summary>A page of results. Pass NextCursor back as ?cursor= for the next page; null means the end.</summary>
public sealed record PageDto<T>(IReadOnlyList<T> Items, string? NextCursor);

public sealed record CreateCaseRequest(
    [Required, MaxLength(CaseFile.MaxTitleLength)] string Title,
    [MaxLength(CaseFile.MaxDescriptionLength)] string? Description);

/// <summary>Only the fields sent are changed. Requires If-Match with the case's ETag.</summary>
public sealed record UpdateCaseRequest(
    [MaxLength(CaseFile.MaxTitleLength)] string? Title,
    [MaxLength(CaseFile.MaxDescriptionLength)] string? Description,
    CaseStatus? Status);

public sealed record CaseSummaryDto(Guid Id, string Number, string Title, CaseStatus Status, Guid CreatedBy, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt)
{
    public static CaseSummaryDto From(CaseFile item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new CaseSummaryDto(item.Id, item.Number, item.Title, item.Status, item.CreatedBy, item.CreatedAt, item.UpdatedAt);
    }
}

public sealed record CaseDto(
    Guid Id,
    string Number,
    string Title,
    string Description,
    CaseStatus Status,
    Guid CreatedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string Version,
    IReadOnlyList<EvidenceDto> Evidence)
{
    public static CaseDto From(CaseFile item, IReadOnlyList<EvidenceSummary> evidence)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(evidence);
        return new CaseDto(
            item.Id, item.Number, item.Title, item.Description, item.Status, item.CreatedBy, item.CreatedAt, item.UpdatedAt,
            item.Version.ToString(System.Globalization.CultureInfo.InvariantCulture), evidence.Select(EvidenceDto.From).ToList());
    }
}

public sealed record AddNoteRequest([Required, MaxLength(CaseNote.MaxBodyLength)] string Body, Guid? CorrectsNoteId);

public sealed record NoteDto(Guid Id, Guid CaseId, Guid AuthorId, string Body, Guid? CorrectsNoteId, DateTimeOffset CreatedAt)
{
    public static NoteDto From(CaseNote note)
    {
        ArgumentNullException.ThrowIfNull(note);
        return new NoteDto(note.Id, note.CaseId, note.AuthorId, note.Body, note.CorrectsNoteId, note.CreatedAt);
    }
}

/// <summary>Reference is the trace id, the address or the transaction hash, matching Kind.</summary>
public sealed record PinEvidenceRequest(
    [Required] EvidenceKind? Kind,
    [Required, MaxLength(80)] string Reference,
    [Required, MaxLength(CaseEvidence.MaxLabelLength)] string Label);

public sealed record EvidenceDto(Guid Id, EvidenceKind Kind, string Reference, string Label, string ContentSha256, Guid AddedBy, DateTimeOffset AddedAt)
{
    public static EvidenceDto From(EvidenceSummary evidence)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        return new EvidenceDto(
            evidence.Id, evidence.Kind, evidence.Reference, evidence.Label, Sha256Digest.ToHex(evidence.ContentSha256),
            evidence.AddedBy, evidence.AddedAt);
    }
}
