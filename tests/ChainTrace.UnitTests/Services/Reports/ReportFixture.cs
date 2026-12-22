using System.Text.Json.Nodes;
using ChainTrace.Core.Abstractions;
using ChainTrace.Core.Cases;
using ChainTrace.Services.Evidence;
using ChainTrace.Services.Reports;

namespace ChainTrace.UnitTests.Services.Reports;

/// <summary>
/// A small SYNTHETIC case: two notes (one a correction), a pinned trace and a pinned address.
/// Addresses, hashes and amounts are made up for tests; none is real chain data.
/// </summary>
internal sealed class ReportFixture
{
    public static readonly DateTimeOffset Opened = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    public static readonly DateTimeOffset GeneratedAt = new(2026, 12, 22, 15, 30, 0, TimeSpan.Zero);

    public const string Seed = "0x1111111111111111111111111111111111111111";
    public const string Peer = "0x2222222222222222222222222222222222222222";
    public const string Exchange = "0x3333333333333333333333333333333333333333";
    public static readonly Guid SnapshotId = Guid.Parse("01938a00-0000-7000-8000-000000000001");

    public Guid Investigator { get; } = Guid.Parse("01938a00-0000-7000-8000-0000000000aa");
    public Guid ReportId { get; } = Guid.Parse("01938a00-0000-7000-8000-0000000000ff");
    public CaseFile Case { get; }
    public List<CaseNote> Notes { get; } = [];
    public List<CaseEvidence> Evidence { get; } = [];

    public ReportFixture(string amountRaw = "1500000000000000000")
    {
        Case = CaseFile.Open(Investigator, 1, "Ransom payment, wallet 0x1111", "Victim paid on 1 December.\nתיאור בעברית.", Opened);
        var first = CaseNote.Write(Case, Investigator, "Funds moved to 0x2222 within an hour.", null, Opened.AddHours(1));
        var second = CaseNote.Write(Case, Investigator, "Correction: it was 0x3333, an exchange deposit address.", first, Opened.AddHours(2));
        Notes.AddRange([first, second]);
        Evidence.Add(CaseEvidence.PinTrace(Case, Guid.Parse("01938a00-0000-7000-8000-000000000001"), "Trace from seed",
            TraceContent(amountRaw), Investigator, Opened.AddHours(3)));
        Evidence.Add(CaseEvidence.PinAddress(Case, 7, "Exchange deposit", AddressContent(), Investigator, Opened.AddHours(4)));
    }

    public ReportInputs Inputs(IReadOnlyList<CaseEvidence>? evidence = null) => new(
        Case,
        Notes,
        evidence ?? Evidence,
        new Dictionary<Guid, string> { [Evidence[0].Id] = "01938a00-0000-7000-8000-000000000001", [Evidence[1].Id] = Exchange },
        [new SnapshotReference(SnapshotId, "etherscan", "account/txlist", "action=txlist&address=" + Seed, 200, Opened, "analytics/0.1.0", new byte[32])]);

    public byte[] Data(string language = "en", ReportInputs? inputs = null) =>
        ReportData.Build(ReportId, language, "report-pdf/1", GeneratedAt, Investigator, inputs ?? Inputs(), _ => "Dana Levi");

    public static byte[] TraceContent(string amountRaw)
    {
        JsonObject Edge(long id, string from, string to, string kind, string amount, string? token, string? symbol, int? decimals) => new()
        {
            ["transferId"] = id,
            ["from"] = from,
            ["to"] = to,
            ["kind"] = kind,
            ["position"] = kind == "Erc20" ? "log:4" : "native",
            ["txHash"] = "0x" + id.ToString("x64", System.Globalization.CultureInfo.InvariantCulture),
            ["blockNumber"] = 21_000_000 + id,
            ["blockTime"] = EvidenceContent.Time(Opened.AddMinutes(id)),
            ["tokenContract"] = token,
            ["symbol"] = symbol,
            ["decimals"] = decimals,
            ["amountRaw"] = amount,
            ["evidence"] = new JsonArray(SnapshotId.ToString()),
        };

        return CanonicalJson.Serialize(new JsonObject
        {
            ["schema"] = EvidenceContent.Schema,
            ["kind"] = "trace",
            ["trace"] = new JsonObject
            {
                ["id"] = "01938a00-0000-7000-8000-000000000001",
                ["seedType"] = "Address",
                ["seed"] = Seed,
                ["maxDepth"] = 2,
                ["fanoutCap"] = 25,
                ["fromBlock"] = null,
                ["toBlock"] = null,
                ["status"] = "Completed",
                ["isPartial"] = false,
                ["completedAt"] = EvidenceContent.Time(Opened.AddHours(3)),
            },
            ["nodes"] = new JsonArray(
                new JsonObject { ["address"] = Seed, ["depth"] = 0, ["isContract"] = false },
                new JsonObject { ["address"] = Peer, ["depth"] = 1, ["isContract"] = false },
                new JsonObject { ["address"] = Exchange, ["depth"] = 2, ["isContract"] = true }),
            ["edges"] = new JsonArray(
                Edge(1, Seed, Peer, "Native", amountRaw, null, null, null),
                Edge(2, Peer, Exchange, "Erc20", "2500000000", "0x4444444444444444444444444444444444444444", "USDT", 6),
                Edge(3, Peer, Exchange, "Internal", "1", null, null, null)),
        });
    }

    public static byte[] AddressContent() => CanonicalJson.Serialize(new JsonObject
    {
        ["schema"] = EvidenceContent.Schema,
        ["kind"] = "address",
        ["address"] = new JsonObject
        {
            ["address"] = Exchange,
            ["isContract"] = true,
            ["firstSeenAt"] = EvidenceContent.Time(Opened),
            ["lastSeenAt"] = EvidenceContent.Time(Opened.AddDays(1)),
        },
        ["totals"] = new JsonArray(new JsonObject
        {
            ["tokenContract"] = null,
            ["symbol"] = null,
            ["decimals"] = null,
            ["transfersIn"] = 2,
            ["transfersOut"] = 0,
            ["receivedRaw"] = "1500000000000000001",
            ["sentRaw"] = "0",
        }),
    });
}
