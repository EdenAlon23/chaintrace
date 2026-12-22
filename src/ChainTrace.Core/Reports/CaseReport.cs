using ChainTrace.Core.Cases;
using ChainTrace.Core.Primitives;

namespace ChainTrace.Core.Reports;

/// <summary>
/// A generated case report, kept exactly as issued. Two hashes:
/// <list type="bullet">
/// <item><description><see cref="DataSha256"/> covers the canonical JSON of everything the report says
/// (case, notes, evidence content). It is printed on every page, and anyone can recompute it.</description></item>
/// <item><description><see cref="PdfSha256"/> covers the PDF file as handed out. The PDF cannot contain its
/// own hash, so this one lives here and in the API.</description></item>
/// </list>
/// Append-only: the database refuses updates and deletes, like notes and evidence.
/// </summary>
public sealed class CaseReport
{
    public const string English = "en";
    public const string Hebrew = "he";

    private CaseReport()
    {
        Language = TemplateVersion = string.Empty;
        Data = DataSha256 = Pdf = PdfSha256 = [];
    }

    public Guid Id { get; private set; }
    public Guid CaseId { get; private set; }
    public Guid GeneratedBy { get; private set; }
    public DateTimeOffset GeneratedAt { get; private set; }
    public string Language { get; private set; }

    /// <summary>Which layout produced the PDF. Re-rendering the data with the same template gives the same bytes.</summary>
    public string TemplateVersion { get; private set; }

    /// <summary>RFC 8785 canonical JSON of the report's content.</summary>
    public byte[] Data { get; private set; }

    public byte[] DataSha256 { get; private set; }
    public byte[] Pdf { get; private set; }
    public byte[] PdfSha256 { get; private set; }

    public static bool IsSupportedLanguage(string? language) => language is English or Hebrew;

    /// <summary>The id is chosen before rendering because the PDF prints it.</summary>
    public static Guid NewId(DateTimeOffset now) => Guid.CreateVersion7(now.ToUniversalTime());

    public static CaseReport Issue(
        Guid id, CaseFile parent, Guid generatedBy, DateTimeOffset generatedAt, string language, string templateVersion, byte[] data, byte[] pdf)
    {
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentException.ThrowIfNullOrWhiteSpace(templateVersion);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(pdf);
        if (!IsSupportedLanguage(language))
        {
            throw new ArgumentException("Language must be \"en\" or \"he\".", nameof(language));
        }

        if (data.Length == 0 || pdf.Length == 0)
        {
            throw new ArgumentException("A report needs both data and a PDF.");
        }

        return new CaseReport
        {
            Id = id,
            CaseId = parent.Id,
            GeneratedBy = generatedBy,
            GeneratedAt = generatedAt.ToUniversalTime(),
            Language = language,
            TemplateVersion = templateVersion,
            Data = data.ToArray(),
            DataSha256 = Sha256Digest.Compute(data),
            Pdf = pdf.ToArray(),
            PdfSha256 = Sha256Digest.Compute(pdf),
        };
    }
}
