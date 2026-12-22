using System.Text;
using ChainTrace.Core.Cases;
using ChainTrace.Core.Primitives;
using ChainTrace.Services.Reports;
using ChainTrace.Services.Reports.Pdf;

namespace ChainTrace.UnitTests.Services.Reports;

public class ReportTests
{
    private static readonly QuestPdfReportRenderer Renderer = new();

    [Fact]
    public void Same_case_data_gives_the_same_data_hash_twice()
    {
        var fixture = new ReportFixture();
        Assert.Equal(Sha256Digest.Compute(fixture.Data()), Sha256Digest.Compute(fixture.Data()));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("he")]
    public void Same_data_renders_to_byte_identical_pdfs(string language)
    {
        var data = new ReportFixture().Data(language);
        var first = Renderer.Render(data);
        var second = Renderer.Render(data);

        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(first, 0, 5));
        Assert.Equal(Sha256Digest.ToHex(Sha256Digest.Compute(first)), Sha256Digest.ToHex(Sha256Digest.Compute(second)));
    }

    [Fact]
    public void One_altered_transfer_row_changes_both_hashes()
    {
        var original = new ReportFixture().Data();
        var altered = new ReportFixture(amountRaw: "1500000000000000002").Data();

        Assert.NotEqual(Sha256Digest.Compute(original), Sha256Digest.Compute(altered));
        Assert.NotEqual(Sha256Digest.Compute(Renderer.Render(original)), Sha256Digest.Compute(Renderer.Render(altered)));
    }

    [Fact]
    public void Rebuilding_from_unchanged_records_reproduces_the_issued_bytes()
    {
        var fixture = new ReportFixture();
        var issued = fixture.Data();
        var rebuilt = ReportData.Rebuild(issued, fixture.Inputs());
        Assert.Equal(issued, rebuilt);
    }

    [Fact]
    public void Rebuilding_after_evidence_was_tampered_with_names_the_item()
    {
        var fixture = new ReportFixture();
        var issued = fixture.Data();

        // Same evidence id, but one transfer amount changed: what a direct database edit would do.
        var tampered = CaseEvidence.PinTrace(fixture.Case, Guid.NewGuid(), "x", ReportFixture.TraceContent("9"), fixture.Investigator, ReportFixture.Opened);
        var forged = fixture.Evidence.Select(e => e.Id == fixture.Evidence[0].Id ? WithId(tampered, e.Id, e) : e).ToList();
        var rebuilt = ReportData.Rebuild(issued, fixture.Inputs(forged));

        Assert.NotEqual(issued, rebuilt);
        Assert.Equal([fixture.Evidence[0].Id], ReportDiff.ChangedRecords(issued, rebuilt));
    }

    [Fact]
    public void Report_data_lists_cited_snapshots_and_corrections()
    {
        var fixture = new ReportFixture();
        Assert.Equal([ReportFixture.SnapshotId], ReportData.CitedSnapshots(fixture.Evidence));

        var json = Encoding.UTF8.GetString(fixture.Data());
        Assert.Contains($"\"correctsNoteId\":\"{fixture.Notes[0].Id}\"", json, StringComparison.Ordinal);
        Assert.Contains("\"schema\":\"chaintrace.report/1\"", json, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("1500000000000000000", 18, "1.5")]
    [InlineData("2500000000", 6, "2,500")]
    [InlineData("1", 18, "<0.00000001")]
    [InlineData("0", 18, "0")]
    [InlineData("123456789", null, "123,456,789")]
    public void Amounts_are_formatted_exactly(string raw, int? decimals, string expected) =>
        Assert.Equal(expected, Units.Format(raw, decimals));

    /// <summary>Copies another item's content under this item's identity, as a forged row would look.</summary>
    private static CaseEvidence WithId(CaseEvidence source, Guid id, CaseEvidence identity)
    {
        var type = typeof(CaseEvidence);
        var copy = (CaseEvidence)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);
        foreach (var property in type.GetProperties())
        {
            var from = property.Name is nameof(CaseEvidence.Content) or nameof(CaseEvidence.ContentSha256) ? source : identity;
            property.SetValue(copy, property.GetValue(from));
        }

        Assert.Equal(id, copy.Id);
        return copy;
    }
}
