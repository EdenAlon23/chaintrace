using System.Text.Json;
using System.Text.Json.Serialization;

namespace ChainTrace.Services.Reports.Pdf;

// Typed view of chaintrace.report/1 for the renderer. The JSON is the record; these types only read it.
#pragma warning disable CA1812 // Instantiated by System.Text.Json.

internal sealed record ReportModel(
    string Schema,
    string TemplateVersion,
    string ReportId,
    string Language,
    string GeneratedAt,
    PersonModel GeneratedBy,
    CaseModel Case,
    IReadOnlyList<NoteModel> Notes,
    IReadOnlyList<EvidenceModel> Evidence,
    IReadOnlyList<SourceModel> Sources)
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip,
    };

    public static ReportModel Parse(ReadOnlySpan<byte> data) =>
        JsonSerializer.Deserialize<ReportModel>(data, Options) ?? throw new InvalidDataException("Empty report data.");

    public static T Read<T>(JsonElement element) =>
        element.Deserialize<T>(Options) ?? throw new InvalidDataException($"Cannot read {typeof(T).Name}.");
}

internal sealed record PersonModel(string Id, string Name);

internal sealed record CaseModel(string Id, string Number, string Title, string Description, string Status, string CreatedAt, PersonModel CreatedBy);

internal sealed record NoteModel(string Id, PersonModel Author, string Body, string? CorrectsNoteId, string CreatedAt);

internal sealed record EvidenceModel(
    string Id, string Kind, string Label, string? Reference, string AddedAt, PersonModel AddedBy, string ContentSha256, JsonElement Content);

internal sealed record SourceModel(
    string Id, string Source, string Endpoint, string Request, int HttpStatus, string FetchedAt, string CollectorVersion, string RawSha256);

// Evidence contents (chaintrace.evidence/1).
internal sealed record TraceContent(TraceInfo Trace, IReadOnlyList<NodeModel> Nodes, IReadOnlyList<EdgeModel> Edges);

internal sealed record TraceInfo(
    string Id, string SeedType, string Seed, int MaxDepth, int FanoutCap, long? FromBlock, long? ToBlock, string Status, bool IsPartial, string? CompletedAt);

internal sealed record NodeModel(string Address, int Depth, bool? IsContract);

internal sealed record EdgeModel(
    long TransferId,
    string From,
    string To,
    string Kind,
    string Position,
    string TxHash,
    long BlockNumber,
    string BlockTime,
    string? TokenContract,
    string? Symbol,
    int? Decimals,
    string AmountRaw,
    IReadOnlyList<string> Evidence);

internal sealed record AddressContent(AddressInfo Address, IReadOnlyList<TotalModel> Totals);

internal sealed record AddressInfo(string Address, bool? IsContract, string? FirstSeenAt, string? LastSeenAt);

internal sealed record TotalModel(
    string? TokenContract, string? Symbol, int? Decimals, long TransfersIn, long TransfersOut, string ReceivedRaw, string SentRaw);

internal sealed record TransactionContent(TransactionInfo Transaction, IReadOnlyList<EdgeModel> Transfers);

internal sealed record TransactionInfo(
    string Hash, long BlockNumber, string BlockTime, string? From, string? To, string? ValueWei, string? FeeWei, string? Status);

#pragma warning restore CA1812
