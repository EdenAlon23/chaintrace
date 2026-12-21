using ChainTrace.Core.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChainTrace.Data.Configurations;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users", table =>
        {
            // Emails are normalised in the domain; the database refuses anything that is not.
            table.HasCheckConstraint("ck_users_email_normalized", "email = lower(btrim(email))");
            table.HasCheckConstraint("ck_users_password_hash_argon2id", "password_hash LIKE '$argon2id$%'");
            table.HasCheckConstraint("ck_users_failed_login_count", "failed_login_count >= 0");
        });

        builder.HasKey(user => user.Id);
        builder.Property(user => user.Id).ValueGeneratedNever();
        builder.Property(user => user.Email).HasMaxLength(254);
        builder.Property(user => user.DisplayName).HasMaxLength(100);
        builder.Property(user => user.PasswordHash).HasMaxLength(256);
        builder.Property(user => user.Role).HasConversion<string>().HasMaxLength(32);

        builder.HasIndex(user => user.Email).IsUnique();
    }
}
