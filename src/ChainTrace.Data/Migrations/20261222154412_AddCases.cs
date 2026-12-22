using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChainTrace.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCases : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateSequence(
                name: "case_number_seq");

            migrationBuilder.CreateTable(
                name: "cases",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    case_number = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cases", x => x.id);
                    table.CheckConstraint("ck_cases_number_format", "case_number ~ '^CT-[0-9]{4}-[0-9]{4,}$'");
                    table.CheckConstraint("ck_cases_status", "status IN ('Open', 'Closed')");
                    table.CheckConstraint("ck_cases_title", "length(title) > 0");
                    table.ForeignKey(
                        name: "fk_cases_users_created_by",
                        column: x => x.created_by,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "case_evidence",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    case_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    trace_job_id = table.Column<Guid>(type: "uuid", nullable: true),
                    address_id = table.Column<long>(type: "bigint", nullable: true),
                    transaction_id = table.Column<long>(type: "bigint", nullable: true),
                    label = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    content = table.Column<byte[]>(type: "bytea", nullable: false),
                    content_sha256 = table.Column<byte[]>(type: "bytea", nullable: false),
                    added_by = table.Column<Guid>(type: "uuid", nullable: false),
                    added_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_case_evidence", x => x.id);
                    table.CheckConstraint("ck_case_evidence_content_sha256", "content_sha256 = sha256(content)");
                    table.CheckConstraint("ck_case_evidence_label", "length(label) > 0");
                    table.CheckConstraint("ck_case_evidence_reference", "(kind = 'Trace' AND trace_job_id IS NOT NULL AND address_id IS NULL AND transaction_id IS NULL) OR (kind = 'Address' AND trace_job_id IS NULL AND address_id IS NOT NULL AND transaction_id IS NULL) OR (kind = 'Transaction' AND trace_job_id IS NULL AND address_id IS NULL AND transaction_id IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_case_evidence_addresses_address_id",
                        column: x => x.address_id,
                        principalTable: "addresses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_case_evidence_cases_case_id",
                        column: x => x.case_id,
                        principalTable: "cases",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_case_evidence_trace_jobs_trace_job_id",
                        column: x => x.trace_job_id,
                        principalTable: "trace_jobs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_case_evidence_transactions_transaction_id",
                        column: x => x.transaction_id,
                        principalTable: "transactions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_case_evidence_users_added_by",
                        column: x => x.added_by,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "case_notes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    case_id = table.Column<Guid>(type: "uuid", nullable: false),
                    author_id = table.Column<Guid>(type: "uuid", nullable: false),
                    body = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: false),
                    corrects_note_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_case_notes", x => x.id);
                    table.CheckConstraint("ck_case_notes_body", "length(body) > 0");
                    table.ForeignKey(
                        name: "fk_case_notes_case_notes_corrects_note_id",
                        column: x => x.corrects_note_id,
                        principalTable: "case_notes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_case_notes_cases_case_id",
                        column: x => x.case_id,
                        principalTable: "cases",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_case_notes_users_author_id",
                        column: x => x.author_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_case_evidence_added_by",
                table: "case_evidence",
                column: "added_by");

            migrationBuilder.CreateIndex(
                name: "ix_case_evidence_address_id",
                table: "case_evidence",
                column: "address_id");

            migrationBuilder.CreateIndex(
                name: "ix_case_evidence_case_id_id",
                table: "case_evidence",
                columns: new[] { "case_id", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_case_evidence_trace_job_id",
                table: "case_evidence",
                column: "trace_job_id");

            migrationBuilder.CreateIndex(
                name: "ix_case_evidence_transaction_id",
                table: "case_evidence",
                column: "transaction_id");

            migrationBuilder.CreateIndex(
                name: "ix_case_notes_author_id",
                table: "case_notes",
                column: "author_id");

            migrationBuilder.CreateIndex(
                name: "ix_case_notes_case_id_id",
                table: "case_notes",
                columns: new[] { "case_id", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_case_notes_corrects_note_id",
                table: "case_notes",
                column: "corrects_note_id");

            migrationBuilder.CreateIndex(
                name: "ix_cases_case_number",
                table: "cases",
                column: "case_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_cases_created_by_id",
                table: "cases",
                columns: new[] { "created_by", "id" });

            // Append-only in the database, not just in the code: notes and pinned evidence cannot be
            // edited, deleted or truncated, even by a bug or a hand-written SQL statement.
            migrationBuilder.Sql(
                """
                CREATE FUNCTION forbid_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION '% on % is not allowed: the table is append-only', TG_OP, TG_TABLE_NAME
                        USING ERRCODE = 'restrict_violation';
                END
                $$;
                CREATE TRIGGER case_notes_append_only BEFORE UPDATE OR DELETE ON case_notes
                    FOR EACH ROW EXECUTE FUNCTION forbid_change();
                CREATE TRIGGER case_notes_no_truncate BEFORE TRUNCATE ON case_notes
                    FOR EACH STATEMENT EXECUTE FUNCTION forbid_change();
                CREATE TRIGGER case_evidence_append_only BEFORE UPDATE OR DELETE ON case_evidence
                    FOR EACH ROW EXECUTE FUNCTION forbid_change();
                CREATE TRIGGER case_evidence_no_truncate BEFORE TRUNCATE ON case_evidence
                    FOR EACH STATEMENT EXECUTE FUNCTION forbid_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Dropping the tables drops their triggers; the function goes last.
            migrationBuilder.DropTable(
                name: "case_evidence");

            migrationBuilder.DropTable(
                name: "case_notes");

            migrationBuilder.DropTable(
                name: "cases");

            migrationBuilder.DropSequence(
                name: "case_number_seq");

            migrationBuilder.Sql("DROP FUNCTION forbid_change();");
        }
    }
}
