using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChainTrace.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddReports : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "reports",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    case_id = table.Column<Guid>(type: "uuid", nullable: false),
                    generated_by = table.Column<Guid>(type: "uuid", nullable: false),
                    generated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    language = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    template_version = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    data = table.Column<byte[]>(type: "bytea", nullable: false),
                    data_sha256 = table.Column<byte[]>(type: "bytea", nullable: false),
                    pdf = table.Column<byte[]>(type: "bytea", nullable: false),
                    pdf_sha256 = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reports", x => x.id);
                    table.CheckConstraint("ck_reports_data_sha256", "data_sha256 = sha256(data)");
                    table.CheckConstraint("ck_reports_language", "language IN ('en', 'he')");
                    table.CheckConstraint("ck_reports_pdf_sha256", "pdf_sha256 = sha256(pdf)");
                    table.ForeignKey(
                        name: "fk_reports_cases_case_id",
                        column: x => x.case_id,
                        principalTable: "cases",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_reports_users_generated_by",
                        column: x => x.generated_by,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_reports_case_id_id",
                table: "reports",
                columns: new[] { "case_id", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_reports_generated_by",
                table: "reports",
                column: "generated_by");

            migrationBuilder.CreateIndex(
                name: "ix_reports_pdf_sha256",
                table: "reports",
                column: "pdf_sha256",
                unique: true);

            // Issued reports are records: like notes and evidence, never edited or removed.
            migrationBuilder.Sql(
                """
                CREATE TRIGGER reports_append_only BEFORE UPDATE OR DELETE ON reports
                    FOR EACH ROW EXECUTE FUNCTION forbid_change();
                CREATE TRIGGER reports_no_truncate BEFORE TRUNCATE ON reports
                    FOR EACH STATEMENT EXECUTE FUNCTION forbid_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER reports_append_only ON reports; DROP TRIGGER reports_no_truncate ON reports;");

            migrationBuilder.DropTable(
                name: "reports");
        }
    }
}
