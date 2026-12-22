using System.Text.Json.Nodes;
using ChainTrace.Services.Evidence;

namespace ChainTrace.Services.Reports;

/// <summary>Names the records whose rebuilt form differs from the issued one, so a failed check says where.</summary>
internal static class ReportDiff
{
    public static IReadOnlyList<Guid> ChangedRecords(byte[] issued, byte[] rebuilt)
    {
        var before = JsonNode.Parse(issued)!.AsObject();
        var after = JsonNode.Parse(rebuilt)!.AsObject();
        var changed = new SortedSet<Guid>();
        foreach (var key in new[] { "notes", "evidence", "sources" })
        {
            var old = Index(before[key]);
            var now = Index(after[key]);
            foreach (var (id, node) in old)
            {
                if (!now.TryGetValue(id, out var current) || !CanonicalJson.Serialize(node).AsSpan().SequenceEqual(CanonicalJson.Serialize(current)))
                {
                    changed.Add(id);
                }
            }
        }

        return [.. changed];
    }

    private static Dictionary<Guid, JsonNode> Index(JsonNode? array) =>
        (array as JsonArray ?? []).Where(n => n is not null).ToDictionary(n => Guid.Parse(n!["id"]!.GetValue<string>()), n => n!);
}
