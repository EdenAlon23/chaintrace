using System.Text.Json.Nodes;
using ChainTrace.Core.Abstractions;
using ChainTrace.Core.Cases;
using ChainTrace.Core.Primitives;
using ChainTrace.Services.Evidence;

namespace ChainTrace.Services.Reports;

/// <summary>Everything a report is built from, read from the database at one moment.</summary>
public sealed record ReportInputs(
    CaseFile Case,
    IReadOnlyList<CaseNote> Notes,
    IReadOnlyList<CaseEvidence> Evidence,
    IReadOnlyDictionary<Guid, string> EvidenceReferences,
    IReadOnlyList<SnapshotReference> Sources);

/// <summary>
/// The report's content as RFC 8785 canonical JSON: the single thing the PDF is drawn from and the
/// thing <c>data_sha256</c> covers. Field names are the report format; change them only together with
/// <see cref="Schema"/>.
/// <para>
/// Each evidence item carries its frozen content, so the report stands on its own: a reader with this
/// JSON can check every evidence hash without access to ChainTrace.
/// </para>
/// </summary>
public static class ReportData
{
    public const string Schema = "chaintrace.report/1";

    public static byte[] Build(
        Guid reportId,
        string language,
        string templateVersion,
        DateTimeOffset generatedAt,
        Guid generatedBy,
        ReportInputs inputs,
        Func<Guid, string> nameOf)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(nameOf);
        var item = inputs.Case;
        var root = new JsonObject
        {
            ["schema"] = Schema,
            ["templateVersion"] = templateVersion,
            ["reportId"] = reportId.ToString(),
            ["language"] = language,
            ["generatedAt"] = EvidenceContent.Time(generatedAt),
            ["generatedBy"] = Person(generatedBy, nameOf),
            ["case"] = new JsonObject
            {
                ["id"] = item.Id.ToString(),
                ["number"] = item.Number,
                ["title"] = item.Title,
                ["description"] = item.Description,
                ["status"] = item.Status.ToString(),
                ["createdAt"] = EvidenceContent.Time(item.CreatedAt),
                ["createdBy"] = Person(item.CreatedBy, nameOf),
            },
        };
        SetRecords(root, inputs, nameOf);
        return CanonicalJson.Serialize(root);
    }

    /// <summary>
    /// Rebuilds the records part (notes, evidence, sources) of an issued report from what the
    /// database holds now, keeping the header and names as issued. If nothing was tampered with,
    /// the result is byte-identical to the stored data.
    /// </summary>
    public static byte[] Rebuild(byte[] issuedData, ReportInputs current)
    {
        ArgumentNullException.ThrowIfNull(issuedData);
        ArgumentNullException.ThrowIfNull(current);
        var root = JsonNode.Parse(issuedData)?.AsObject() ?? throw new InvalidDataException("Report data is not a JSON object.");
        var names = IssuedNames(root);
        SetRecords(root, current, id => names.TryGetValue(id, out var name) ? name : string.Empty);
        return CanonicalJson.Serialize(root);
    }

    /// <summary>Ids of the notes and evidence an issued report covers.</summary>
    public static (HashSet<Guid> Notes, HashSet<Guid> Evidence) CoveredIds(byte[] issuedData)
    {
        var root = JsonNode.Parse(issuedData)?.AsObject() ?? throw new InvalidDataException("Report data is not a JSON object.");
        return (Ids(root["notes"]), Ids(root["evidence"]));
    }

    /// <summary>Snapshot ids cited by evidence edges; the report lists their source responses.</summary>
    public static HashSet<Guid> CitedSnapshots(IEnumerable<CaseEvidence> evidence)
    {
        var ids = new HashSet<Guid>();
        foreach (var item in evidence)
        {
            var content = JsonNode.Parse(item.Content);
            foreach (var key in new[] { "edges", "transfers" })
            {
                if (content?[key] is not JsonArray edges)
                {
                    continue;
                }

                foreach (var edge in edges)
                {
                    if (edge?["evidence"] is JsonArray snapshots)
                    {
                        foreach (var id in snapshots)
                        {
                            if (Guid.TryParse(id?.GetValue<string>(), out var guid))
                            {
                                ids.Add(guid);
                            }
                        }
                    }
                }
            }
        }

        return ids;
    }

    private static void SetRecords(JsonObject root, ReportInputs inputs, Func<Guid, string> nameOf)
    {
        root["notes"] = new JsonArray(inputs.Notes.Select(note => (JsonNode)new JsonObject
        {
            ["id"] = note.Id.ToString(),
            ["author"] = Person(note.AuthorId, nameOf),
            ["body"] = note.Body,
            ["correctsNoteId"] = note.CorrectsNoteId?.ToString(),
            ["createdAt"] = EvidenceContent.Time(note.CreatedAt),
        }).ToArray());

        root["evidence"] = new JsonArray(inputs.Evidence.Select(item => (JsonNode)new JsonObject
        {
            ["id"] = item.Id.ToString(),
            ["kind"] = item.Kind.ToString(),
            ["label"] = item.Label,
            ["reference"] = inputs.EvidenceReferences.TryGetValue(item.Id, out var reference) ? reference : null,
            ["addedAt"] = EvidenceContent.Time(item.AddedAt),
            ["addedBy"] = Person(item.AddedBy, nameOf),
            // Hash of the bytes held now, not the recorded one: a tampered row shows up here.
            ["contentSha256"] = Sha256Digest.ToHex(Sha256Digest.Compute(item.Content)),
            ["content"] = JsonNode.Parse(item.Content),
        }).ToArray());

        root["sources"] = new JsonArray(inputs.Sources.Select(source => (JsonNode)new JsonObject
        {
            ["id"] = source.Id.ToString(),
            ["source"] = source.Source,
            ["endpoint"] = source.Endpoint,
            ["request"] = source.RequestCanonical,
            ["httpStatus"] = source.HttpStatus,
            ["fetchedAt"] = EvidenceContent.Time(source.FetchedAt),
            ["collectorVersion"] = source.CollectorVersion,
            ["rawSha256"] = Sha256Digest.ToHex(source.RawSha256),
        }).ToArray());
    }

    private static JsonObject Person(Guid id, Func<Guid, string> nameOf) =>
        new() { ["id"] = id.ToString(), ["name"] = nameOf(id) };

    private static Dictionary<Guid, string> IssuedNames(JsonObject root)
    {
        var names = new Dictionary<Guid, string>();
        void Collect(JsonNode? node)
        {
            switch (node)
            {
                case JsonObject obj:
                    if (obj.Count == 2 && obj["id"] is JsonValue id && obj["name"] is JsonValue name
                        && Guid.TryParse(id.GetValue<string>(), out var guid))
                    {
                        names[guid] = name.GetValue<string>();
                    }

                    foreach (var (_, value) in obj)
                    {
                        Collect(value);
                    }

                    break;
                case JsonArray array:
                    foreach (var value in array)
                    {
                        Collect(value);
                    }

                    break;
            }
        }

        Collect(root["generatedBy"]);
        Collect(root["case"]);
        Collect(root["notes"]);
        foreach (var item in root["evidence"]?.AsArray() ?? [])
        {
            Collect(item?["addedBy"]);
        }

        return names;
    }

    private static HashSet<Guid> Ids(JsonNode? array) =>
        (array as JsonArray ?? []).Select(item => Guid.Parse(item!["id"]!.GetValue<string>())).ToHashSet();
}
