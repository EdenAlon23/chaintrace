using System;
using System.Globalization;
using System.Numerics;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChainTrace.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTracing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_transfers_transaction_id_kind_ordinal",
                table: "transfers");

            migrationBuilder.DropCheckConstraint(
                name: "ck_transfers_ordinal",
                table: "transfers");

            // Keep any existing rows meaningful: convert the integer ordinal to the text position
            // before dropping it, instead of filling a default that would violate the new CHECK.
            migrationBuilder.AddColumn<string>(
                name: "position",
                table: "transfers",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE transfers SET position = CASE kind
                    WHEN 'Native' THEN 'native'
                    WHEN 'Erc20' THEN 'log:' || ordinal
                    ELSE 'trace:' || ordinal END;
                ALTER TABLE transfers ALTER COLUMN position SET NOT NULL;
                """);

            migrationBuilder.DropColumn(
                name: "ordinal",
                table: "transfers");

            migrationBuilder.AlterColumn<BigInteger>(
                name: "value_wei",
                table: "transactions",
                type: "numeric(78,0)",
                nullable: true,
                oldClrType: typeof(BigInteger),
                oldType: "numeric(78,0)");

            migrationBuilder.AlterColumn<string>(
                name: "status",
                table: "transactions",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(16)",
                oldMaxLength: 16);

            migrationBuilder.AlterColumn<long>(
                name: "from_address_id",
                table: "transactions",
                type: "bigint",
                nullable: true,
                oldClrType: typeof(long),
                oldType: "bigint");

            migrationBuilder.AlterColumn<BigInteger>(
                name: "fee_wei",
                table: "transactions",
                type: "numeric(78,0)",
                nullable: true,
                oldClrType: typeof(BigInteger),
                oldType: "numeric(78,0)");

            migrationBuilder.AlterColumn<string>(
                name: "symbol",
                table: "assets",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(32)",
                oldMaxLength: 32);

            migrationBuilder.AlterColumn<byte>(
                name: "decimals",
                table: "assets",
                type: "smallint",
                nullable: true,
                oldClrType: typeof(byte),
                oldType: "smallint");

            migrationBuilder.CreateTable(
                name: "trace_jobs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                    chain_id = table.Column<short>(type: "smallint", nullable: false),
                    seed_type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    seed_value = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    max_depth = table.Column<int>(type: "integer", nullable: false),
                    fanout_cap = table.Column<int>(type: "integer", nullable: false),
                    from_block = table.Column<long>(type: "bigint", nullable: true),
                    to_block = table.Column<long>(type: "bigint", nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    locked_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    is_partial = table.Column<bool>(type: "boolean", nullable: false),
                    addresses_expanded = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_trace_jobs", x => x.id);
                    table.CheckConstraint("ck_trace_jobs_block_range", "from_block IS NULL OR to_block IS NULL OR from_block <= to_block");
                    table.CheckConstraint("ck_trace_jobs_fanout_cap", "fanout_cap BETWEEN 1 AND 25");
                    table.CheckConstraint("ck_trace_jobs_max_depth", "max_depth BETWEEN 1 AND 2");
                    table.ForeignKey(
                        name: "fk_trace_jobs_chains_chain_id",
                        column: x => x.chain_id,
                        principalTable: "chains",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trace_jobs_users_requested_by",
                        column: x => x.requested_by,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "trace_edges",
                columns: table => new
                {
                    trace_job_id = table.Column<Guid>(type: "uuid", nullable: false),
                    transfer_id = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_trace_edges", x => new { x.trace_job_id, x.transfer_id });
                    table.ForeignKey(
                        name: "fk_trace_edges_trace_jobs_trace_job_id",
                        column: x => x.trace_job_id,
                        principalTable: "trace_jobs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_trace_edges_transfers_transfer_id",
                        column: x => x.transfer_id,
                        principalTable: "transfers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "trace_nodes",
                columns: table => new
                {
                    trace_job_id = table.Column<Guid>(type: "uuid", nullable: false),
                    address_id = table.Column<long>(type: "bigint", nullable: false),
                    depth = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_trace_nodes", x => new { x.trace_job_id, x.address_id });
                    table.CheckConstraint("ck_trace_nodes_depth", "depth >= 0");
                    table.ForeignKey(
                        name: "fk_trace_nodes_addresses_address_id",
                        column: x => x.address_id,
                        principalTable: "addresses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trace_nodes_trace_jobs_trace_job_id",
                        column: x => x.trace_job_id,
                        principalTable: "trace_jobs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_transfers_transaction_id_kind_position",
                table: "transfers",
                columns: new[] { "transaction_id", "kind", "position" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_transfers_position",
                table: "transfers",
                sql: "position ~ '^(native|log:[0-9]+|trace:[0-9]+(_[0-9]+)*)$'");

            migrationBuilder.AddCheckConstraint(
                name: "ck_transactions_details_all_or_none",
                table: "transactions",
                sql: "(from_address_id IS NULL AND value_wei IS NULL AND fee_wei IS NULL AND status IS NULL) OR (from_address_id IS NOT NULL AND value_wei IS NOT NULL AND fee_wei IS NOT NULL AND status IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_assets_native_has_metadata",
                table: "assets",
                sql: "NOT is_native OR (symbol IS NOT NULL AND decimals IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "ix_trace_edges_transfer_id",
                table: "trace_edges",
                column: "transfer_id");

            migrationBuilder.CreateIndex(
                name: "ix_trace_jobs_chain_id",
                table: "trace_jobs",
                column: "chain_id");

            migrationBuilder.CreateIndex(
                name: "ix_trace_jobs_claimable",
                table: "trace_jobs",
                column: "created_at",
                filter: "status IN ('Pending', 'Running')");

            migrationBuilder.CreateIndex(
                name: "ix_trace_jobs_requested_by_created_at",
                table: "trace_jobs",
                columns: new[] { "requested_by", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_trace_nodes_address_id",
                table: "trace_nodes",
                column: "address_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "trace_edges");

            migrationBuilder.DropTable(
                name: "trace_nodes");

            migrationBuilder.DropTable(
                name: "trace_jobs");

            migrationBuilder.DropIndex(
                name: "ix_transfers_transaction_id_kind_position",
                table: "transfers");

            migrationBuilder.DropCheckConstraint(
                name: "ck_transfers_position",
                table: "transfers");

            migrationBuilder.DropCheckConstraint(
                name: "ck_transactions_details_all_or_none",
                table: "transactions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_assets_native_has_metadata",
                table: "assets");

            migrationBuilder.DropColumn(
                name: "position",
                table: "transfers");

            migrationBuilder.AddColumn<int>(
                name: "ordinal",
                table: "transfers",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AlterColumn<BigInteger>(
                name: "value_wei",
                table: "transactions",
                type: "numeric(78,0)",
                nullable: false,
                defaultValue: BigInteger.Parse("0", NumberFormatInfo.InvariantInfo),
                oldClrType: typeof(BigInteger),
                oldType: "numeric(78,0)",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "status",
                table: "transactions",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "character varying(16)",
                oldMaxLength: 16,
                oldNullable: true);

            migrationBuilder.AlterColumn<long>(
                name: "from_address_id",
                table: "transactions",
                type: "bigint",
                nullable: false,
                defaultValue: 0L,
                oldClrType: typeof(long),
                oldType: "bigint",
                oldNullable: true);

            migrationBuilder.AlterColumn<BigInteger>(
                name: "fee_wei",
                table: "transactions",
                type: "numeric(78,0)",
                nullable: false,
                defaultValue: BigInteger.Parse("0", NumberFormatInfo.InvariantInfo),
                oldClrType: typeof(BigInteger),
                oldType: "numeric(78,0)",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "symbol",
                table: "assets",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "character varying(32)",
                oldMaxLength: 32,
                oldNullable: true);

            migrationBuilder.AlterColumn<byte>(
                name: "decimals",
                table: "assets",
                type: "smallint",
                nullable: false,
                defaultValue: (byte)0,
                oldClrType: typeof(byte),
                oldType: "smallint",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_transfers_transaction_id_kind_ordinal",
                table: "transfers",
                columns: new[] { "transaction_id", "kind", "ordinal" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_transfers_ordinal",
                table: "transfers",
                sql: "ordinal >= 0");
        }
    }
}
