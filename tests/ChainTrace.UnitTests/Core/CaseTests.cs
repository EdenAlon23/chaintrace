using ChainTrace.Core.Cases;

namespace ChainTrace.UnitTests.Core;

public class CaseTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);

    private static CaseFile NewCase() => CaseFile.Open(Guid.NewGuid(), 7, "Ransom wallet", null, Now);

    [Theory]
    [InlineData(2026, 1, "CT-2026-0001")]
    [InlineData(2026, 12345, "CT-2026-12345")]
    public void Numbers_follow_the_case_file_format(int year, long sequence, string expected) =>
        Assert.Equal(expected, CaseFile.FormatNumber(year, sequence));

    [Fact]
    public void Number_uses_the_utc_year()
    {
        var item = CaseFile.Open(Guid.NewGuid(), 3, "t", null, new DateTimeOffset(2027, 1, 1, 1, 0, 0, TimeSpan.FromHours(2)));
        Assert.Equal("CT-2026-0003", item.Number);
    }

    [Fact]
    public void Bidi_overrides_and_control_characters_are_removed_from_text()
    {
        // U+202E would make "gpj.exe" display as "exe.jpg".
        var item = CaseFile.Open(Guid.NewGuid(), 1, "  Wallet \u202Egpj.exe\u0007 ", "line 1\r\nline 2\u200B", Now);
        Assert.Equal("Wallet gpj.exe", item.Title);
        Assert.Equal("line 1\nline 2", item.Description);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\u202E")]
    public void Title_must_have_visible_text(string title) =>
        Assert.Throws<ArgumentException>(() => CaseFile.Open(Guid.NewGuid(), 1, title, null, Now));

    [Fact]
    public void Update_changes_only_what_is_given()
    {
        var item = NewCase();
        item.Update(null, "new description", CaseStatus.Closed, Now.AddHours(1));
        Assert.Equal(("Ransom wallet", "new description", CaseStatus.Closed), (item.Title, item.Description, item.Status));
        Assert.Equal(Now.AddHours(1), item.UpdatedAt);
    }

    [Fact]
    public void A_closed_case_takes_no_notes()
    {
        var item = NewCase();
        item.Update(null, null, CaseStatus.Closed, Now);
        Assert.Throws<CaseRuleException>(() => CaseNote.Write(item, Guid.NewGuid(), "late note", null, Now));
    }

    [Fact]
    public void A_note_corrects_only_a_note_of_the_same_case()
    {
        var first = NewCase();
        var second = NewCase();
        var original = CaseNote.Write(first, Guid.NewGuid(), "amount was 5 ETH", null, Now);

        var correction = CaseNote.Write(first, Guid.NewGuid(), "amount was 0.5 ETH", original, Now);
        Assert.Equal(original.Id, correction.CorrectsNoteId);
        Assert.Throws<CaseRuleException>(() => CaseNote.Write(second, Guid.NewGuid(), "x", original, Now));
    }

    [Fact]
    public void Evidence_hash_is_the_sha256_of_its_content()
    {
        var content = "{\"kind\":\"address\"}"u8.ToArray();
        var evidence = CaseEvidence.PinAddress(NewCase(), 42, "Suspect wallet", content, Guid.NewGuid(), Now);
        Assert.Equal(System.Security.Cryptography.SHA256.HashData(content), evidence.ContentSha256);
        Assert.Equal((EvidenceKind.Address, 42L, (Guid?)null), (evidence.Kind, evidence.AddressId!.Value, evidence.TraceJobId));
    }
}
