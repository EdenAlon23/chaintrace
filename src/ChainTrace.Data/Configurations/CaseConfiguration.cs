using ChainTrace.Core.Cases;
using ChainTrace.Core.ChainData;
using ChainTrace.Core.Identity;
using ChainTrace.Core.Tracing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChainTrace.Data.Configurations;

internal sealed class CaseFileConfiguration : IEntityTypeConfiguration<CaseFile>
{
    public const string NumberSequence = "case_number_seq";

    public void Configure(EntityTypeBuilder<CaseFile> builder)
    {
        builder.ToTable("cases", table =>
        {
            table.HasCheckConstraint("ck_cases_number_format", $"case_number ~ '{CaseFile.NumberSqlPattern}'");
            table.HasCheckConstraint("ck_cases_status", "status IN ('Open', 'Closed')");
            table.HasCheckConstraint("ck_cases_title", "length(title) > 0");
        });

        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).ValueGeneratedNever();
        builder.Property(item => item.Number).HasColumnName("case_number").HasMaxLength(32);
        builder.Property(item => item.Title).HasMaxLength(CaseFile.MaxTitleLength);
        builder.Property(item => item.Description).HasMaxLength(CaseFile.MaxDescriptionLength);
        builder.Property(item => item.Status).HasConversion<string>().HasMaxLength(16);

        // xmin is PostgreSQL's row version: EF adds "WHERE xmin = <value read>" to every UPDATE.
        builder.Property(item => item.Version).IsRowVersion();

        builder.HasIndex(item => item.Number).IsUnique();
        builder.HasIndex(item => new { item.CreatedBy, item.Id });

        builder.HasOne<User>().WithMany().HasForeignKey(item => item.CreatedBy).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CaseNoteConfiguration : IEntityTypeConfiguration<CaseNote>
{
    public void Configure(EntityTypeBuilder<CaseNote> builder)
    {
        builder.ToTable("case_notes", table => table.HasCheckConstraint("ck_case_notes_body", "length(body) > 0"));
        builder.HasKey(note => note.Id);
        builder.Property(note => note.Id).ValueGeneratedNever();
        builder.Property(note => note.Body).HasMaxLength(CaseNote.MaxBodyLength);
        builder.HasIndex(note => new { note.CaseId, note.Id });

        builder.HasOne<CaseFile>().WithMany().HasForeignKey(note => note.CaseId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(note => note.AuthorId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CaseNote>().WithMany().HasForeignKey(note => note.CorrectsNoteId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CaseEvidenceConfiguration : IEntityTypeConfiguration<CaseEvidence>
{
    public void Configure(EntityTypeBuilder<CaseEvidence> builder)
    {
        builder.ToTable("case_evidence", table =>
        {
            // Exactly one reference, and the one that matches the kind.
            table.HasCheckConstraint(
                "ck_case_evidence_reference",
                "(kind = 'Trace' AND trace_job_id IS NOT NULL AND address_id IS NULL AND transaction_id IS NULL) OR " +
                "(kind = 'Address' AND trace_job_id IS NULL AND address_id IS NOT NULL AND transaction_id IS NULL) OR " +
                "(kind = 'Transaction' AND trace_job_id IS NULL AND address_id IS NULL AND transaction_id IS NOT NULL)");
            // The database itself recomputes the hash: a row whose content was swapped cannot be inserted.
            table.HasCheckConstraint("ck_case_evidence_content_sha256", "content_sha256 = sha256(content)");
            table.HasCheckConstraint("ck_case_evidence_label", "length(label) > 0");
        });

        builder.HasKey(evidence => evidence.Id);
        builder.Property(evidence => evidence.Id).ValueGeneratedNever();
        builder.Property(evidence => evidence.Kind).HasConversion<string>().HasMaxLength(16);
        builder.Property(evidence => evidence.Label).HasMaxLength(CaseEvidence.MaxLabelLength);
        builder.HasIndex(evidence => new { evidence.CaseId, evidence.Id });

        builder.HasOne<CaseFile>().WithMany().HasForeignKey(evidence => evidence.CaseId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(evidence => evidence.AddedBy).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TraceJob>().WithMany().HasForeignKey(evidence => evidence.TraceJobId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Address>().WithMany().HasForeignKey(evidence => evidence.AddressId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ChainTransaction>().WithMany().HasForeignKey(evidence => evidence.TransactionId).OnDelete(DeleteBehavior.Restrict);
    }
}
