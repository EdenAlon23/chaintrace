using ChainTrace.Core.Cases;
using ChainTrace.Core.Identity;
using ChainTrace.Core.Reports;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChainTrace.Data.Configurations;

internal sealed class CaseReportConfiguration : IEntityTypeConfiguration<CaseReport>
{
    public void Configure(EntityTypeBuilder<CaseReport> builder)
    {
        builder.ToTable("reports", table =>
        {
            table.HasCheckConstraint("ck_reports_language", "language IN ('en', 'he')");
            // The database itself refuses a row whose recorded hashes do not match its bytes.
            table.HasCheckConstraint("ck_reports_data_sha256", "data_sha256 = sha256(data)");
            table.HasCheckConstraint("ck_reports_pdf_sha256", "pdf_sha256 = sha256(pdf)");
        });

        builder.Property(report => report.Id).ValueGeneratedNever();
        builder.Property(report => report.Language).HasMaxLength(2);
        builder.Property(report => report.TemplateVersion).HasMaxLength(32);
        builder.HasIndex(report => new { report.CaseId, report.Id });
        // "I was handed this PDF: did we issue it?" is a lookup by file hash.
        builder.HasIndex(report => report.PdfSha256).IsUnique();

        builder.HasOne<CaseFile>().WithMany().HasForeignKey(report => report.CaseId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(report => report.GeneratedBy).OnDelete(DeleteBehavior.Restrict);
    }
}
