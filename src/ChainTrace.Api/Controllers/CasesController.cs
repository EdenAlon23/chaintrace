using System.Globalization;
using ChainTrace.Api.Auth;
using ChainTrace.Api.Contracts;
using ChainTrace.Core.Cases;
using ChainTrace.Core.Primitives;
using ChainTrace.Services.Cases;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace ChainTrace.Api.Controllers;

/// <summary>
/// Cases, their append-only notes, and pinned evidence. A case the caller may not see answers 404,
/// as if it did not exist.
/// </summary>
[ApiController]
[Route("api/v1/cases")]
[Authorize(Policy = AuthConstants.InvestigatorPolicy)]
public sealed class CasesController(CaseService cases) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<CaseDto>> Open(CreateCaseRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var item = await cases.OpenAsync(User.ToCaller(), request.Title, request.Description, cancellationToken);
        SetETag(item);
        return CreatedAtAction(nameof(Get), new { id = item.Id }, CaseDto.From(item, []));
    }

    /// <summary>Newest first. Investigators see their own cases; admins see all.</summary>
    [HttpGet]
    public async Task<ActionResult<PageDto<CaseSummaryDto>>> List(
        [FromQuery] CaseStatus? status = null,
        [FromQuery] Guid? cursor = null,
        [FromQuery, System.ComponentModel.DataAnnotations.Range(1, 100)] int limit = 50,
        CancellationToken cancellationToken = default)
    {
        var items = await cases.ListAsync(User.ToCaller(), status, cursor, limit, cancellationToken);
        return new PageDto<CaseSummaryDto>(
            items.Select(CaseSummaryDto.From).ToList(), items.Count == limit ? items[^1].Id.ToString() : null);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<CaseDto>> Get(Guid id, CancellationToken cancellationToken)
    {
        var details = await cases.GetAsync(User.ToCaller(), id, cancellationToken);
        if (details is null)
        {
            return NotFound();
        }

        SetETag(details.Case);
        return CaseDto.From(details.Case, details.Evidence);
    }

    /// <summary>
    /// Requires If-Match with the ETag from GET. Without it: 428. If someone changed the case in
    /// between: 412, and the client must re-read instead of silently overwriting their edit.
    /// </summary>
    [HttpPatch("{id:guid}")]
    public async Task<ActionResult<CaseDto>> Update(Guid id, UpdateCaseRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var ifMatch = Request.GetTypedHeaders().IfMatch;
        if (ifMatch is not { Count: 1 } || ifMatch[0].IsWeak || !TryParseVersion(ifMatch[0].Tag.Value, out var version))
        {
            return Problem(statusCode: StatusCodes.Status428PreconditionRequired, title: "Send If-Match with the case's ETag.");
        }

        var caller = User.ToCaller();
        var item = await cases.UpdateAsync(caller, id, version, new CaseChanges(request.Title, request.Description, request.Status), cancellationToken);
        if (item is null)
        {
            return NotFound();
        }

        var details = await cases.GetAsync(caller, id, cancellationToken);
        SetETag(details!.Case);
        return CaseDto.From(details.Case, details.Evidence);
    }

    [HttpPost("{id:guid}/notes")]
    public async Task<ActionResult<NoteDto>> AddNote(Guid id, AddNoteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var note = await cases.AddNoteAsync(User.ToCaller(), id, request.Body, request.CorrectsNoteId, cancellationToken);
        return note is null ? NotFound() : StatusCode(StatusCodes.Status201Created, NoteDto.From(note));
    }

    /// <summary>Oldest first, the order a case file is read in.</summary>
    [HttpGet("{id:guid}/notes")]
    public async Task<ActionResult<PageDto<NoteDto>>> Notes(
        Guid id,
        [FromQuery] Guid? cursor = null,
        [FromQuery, System.ComponentModel.DataAnnotations.Range(1, 100)] int limit = 50,
        CancellationToken cancellationToken = default)
    {
        var notes = await cases.ListNotesAsync(User.ToCaller(), id, cursor, limit, cancellationToken);
        return notes is null
            ? NotFound()
            : new PageDto<NoteDto>(notes.Select(NoteDto.From).ToList(), notes.Count == limit ? notes[^1].Id.ToString() : null);
    }

    [HttpPost("{id:guid}/evidence")]
    public async Task<ActionResult<EvidenceDto>> Pin(Guid id, PinEvidenceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var evidence = await cases.PinAsync(User.ToCaller(), id, request.Kind!.Value, request.Reference, request.Label, cancellationToken);
        if (evidence is null)
        {
            return NotFound();
        }

        var dto = new EvidenceDto(
            evidence.Id, evidence.Kind, request.Reference.Trim().ToLowerInvariant(), evidence.Label,
            Sha256Digest.ToHex(evidence.ContentSha256), evidence.AddedBy, evidence.AddedAt);
        return CreatedAtAction(nameof(EvidenceContent), new { id, evidenceId = evidence.Id }, dto);
    }

    /// <summary>The exact bytes that were hashed. Anyone can check: sha256sum of this body equals X-Content-SHA256.</summary>
    [HttpGet("{id:guid}/evidence/{evidenceId:guid}/content")]
    public async Task<IActionResult> EvidenceContent(Guid id, Guid evidenceId, CancellationToken cancellationToken)
    {
        var evidence = await cases.GetEvidenceAsync(User.ToCaller(), id, evidenceId, cancellationToken);
        if (evidence is null)
        {
            return NotFound();
        }

        var hash = Sha256Digest.ToHex(evidence.ContentSha256);
        Response.Headers["X-Content-SHA256"] = hash;
        Response.Headers.ETag = $"\"{hash}\"";
        return File(evidence.Content, "application/json");
    }

    private void SetETag(CaseFile item) =>
        Response.Headers.ETag = new EntityTagHeaderValue($"\"{item.Version.ToString(CultureInfo.InvariantCulture)}\"").ToString();

    private static bool TryParseVersion(string? tag, out uint version)
    {
        version = 0;
        return tag is { Length: > 2 } && tag[0] == '"' && tag[^1] == '"'
            && uint.TryParse(tag.AsSpan(1, tag.Length - 2), NumberStyles.None, CultureInfo.InvariantCulture, out version);
    }
}
