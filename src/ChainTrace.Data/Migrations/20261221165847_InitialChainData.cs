using System;
using System.Numerics;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ChainTrace.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialChainData : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "chains",
                columns: table => new
                {
                    id = table.Column<short>(type: "smallint", nullable: false),
                    code = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ledger_model = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_chains", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "fetch_snapshots",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    source = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    endpoint = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    request_canonical = table.Column<string>(type: "text", nullable: false),
                    response_raw = table.Column<byte[]>(type: "bytea", nullable: false),
                    raw_sha256 = table.Column<byte[]>(type: "bytea", nullable: false),
                    canonical_sha256 = table.Column<byte[]>(type: "bytea", nullable: false),
                    http_status = table.Column<int>(type: "integer", nullable: false),
                    fetched_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    collector_version = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_fetch_snapshots", x => x.id);
                    table.CheckConstraint("ck_fetch_snapshots_canonical_sha256", "octet_length(canonical_sha256) = 32");
                    table.CheckConstraint("ck_fetch_snapshots_raw_sha256", "octet_length(raw_sha256) = 32");
                });

            migrationBuilder.CreateTable(
                name: "addresses",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    chain_id = table.Column<short>(type: "smallint", nullable: false),
                    address = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    is_contract = table.Column<bool>(type: "boolean", nullable: true),
                    first_seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_addresses", x => x.id);
                    table.CheckConstraint("ck_addresses_eth_format", "chain_id <> 1 OR address ~ '^0x[0-9a-f]{40}$'");
                    table.ForeignKey(
                        name: "fk_addresses_chains_chain_id",
                        column: x => x.chain_id,
                        principalTable: "chains",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "assets",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    chain_id = table.Column<short>(type: "smallint", nullable: false),
                    contract_address_id = table.Column<long>(type: "bigint", nullable: true),
                    symbol = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    decimals = table.Column<byte>(type: "smallint", nullable: false),
                    is_native = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_assets", x => x.id);
                    table.CheckConstraint("ck_assets_decimals", "decimals <= 36");
                    table.CheckConstraint("ck_assets_native_has_no_contract", "is_native = (contract_address_id IS NULL)");
                    table.ForeignKey(
                        name: "fk_assets_addresses_contract_address_id",
                        column: x => x.contract_address_id,
                        principalTable: "addresses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_assets_chains_chain_id",
                        column: x => x.chain_id,
                        principalTable: "chains",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "transactions",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    chain_id = table.Column<short>(type: "smallint", nullable: false),
                    tx_hash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    block_number = table.Column<long>(type: "bigint", nullable: false),
                    block_time = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    from_address_id = table.Column<long>(type: "bigint", nullable: false),
                    to_address_id = table.Column<long>(type: "bigint", nullable: true),
                    value_wei = table.Column<BigInteger>(type: "numeric(78,0)", nullable: false),
                    fee_wei = table.Column<BigInteger>(type: "numeric(78,0)", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_transactions", x => x.id);
                    table.CheckConstraint("ck_transactions_block_number", "block_number >= 0");
                    table.CheckConstraint("ck_transactions_eth_hash_format", "chain_id <> 1 OR tx_hash ~ '^0x[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_transactions_fee_wei", "fee_wei >= 0 AND fee_wei < 115792089237316195423570985008687907853269984665640564039457584007913129639936");
                    table.CheckConstraint("ck_transactions_value_wei", "value_wei >= 0 AND value_wei < 115792089237316195423570985008687907853269984665640564039457584007913129639936");
                    table.ForeignKey(
                        name: "fk_transactions_addresses_from_address_id",
                        column: x => x.from_address_id,
                        principalTable: "addresses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_transactions_addresses_to_address_id",
                        column: x => x.to_address_id,
                        principalTable: "addresses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_transactions_chains_chain_id",
                        column: x => x.chain_id,
                        principalTable: "chains",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "transfers",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    transaction_id = table.Column<long>(type: "bigint", nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ordinal = table.Column<int>(type: "integer", nullable: false),
                    from_address_id = table.Column<long>(type: "bigint", nullable: false),
                    to_address_id = table.Column<long>(type: "bigint", nullable: false),
                    asset_id = table.Column<int>(type: "integer", nullable: false),
                    amount_raw = table.Column<BigInteger>(type: "numeric(78,0)", nullable: false),
                    block_time = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_transfers", x => x.id);
                    table.CheckConstraint("ck_transfers_amount_raw", "amount_raw >= 0 AND amount_raw < 115792089237316195423570985008687907853269984665640564039457584007913129639936");
                    table.CheckConstraint("ck_transfers_ordinal", "ordinal >= 0");
                    table.ForeignKey(
                        name: "fk_transfers_addresses_from_address_id",
                        column: x => x.from_address_id,
                        principalTable: "addresses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_transfers_addresses_to_address_id",
                        column: x => x.to_address_id,
                        principalTable: "addresses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_transfers_assets_asset_id",
                        column: x => x.asset_id,
                        principalTable: "assets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_transfers_transactions_transaction_id",
                        column: x => x.transaction_id,
                        principalTable: "transactions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "transfer_sources",
                columns: table => new
                {
                    transfer_id = table.Column<long>(type: "bigint", nullable: false),
                    snapshot_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_transfer_sources", x => new { x.transfer_id, x.snapshot_id });
                    table.ForeignKey(
                        name: "fk_transfer_sources_fetch_snapshots_snapshot_id",
                        column: x => x.snapshot_id,
                        principalTable: "fetch_snapshots",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_transfer_sources_transfers_transfer_id",
                        column: x => x.transfer_id,
                        principalTable: "transfers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "chains",
                columns: new[] { "id", "code", "ledger_model", "name" },
                values: new object[] { (short)1, "eth", "Account", "Ethereum" });

            migrationBuilder.InsertData(
                table: "assets",
                columns: new[] { "id", "chain_id", "contract_address_id", "decimals", "is_native", "symbol" },
                values: new object[] { 1, (short)1, null, (byte)18, true, "ETH" });

            migrationBuilder.CreateIndex(
                name: "ix_addresses_chain_id_address",
                table: "addresses",
                columns: new[] { "chain_id", "address" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_assets_chain_id_contract_address_id",
                table: "assets",
                columns: new[] { "chain_id", "contract_address_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_assets_contract_address_id",
                table: "assets",
                column: "contract_address_id");

            migrationBuilder.CreateIndex(
                name: "ux_assets_one_native_per_chain",
                table: "assets",
                column: "chain_id",
                unique: true,
                filter: "is_native");

            migrationBuilder.CreateIndex(
                name: "ix_chains_code",
                table: "chains",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_fetch_snapshots_canonical_sha256",
                table: "fetch_snapshots",
                column: "canonical_sha256");

            migrationBuilder.CreateIndex(
                name: "ix_fetch_snapshots_fetched_at",
                table: "fetch_snapshots",
                column: "fetched_at");

            migrationBuilder.CreateIndex(
                name: "ix_transactions_block_time",
                table: "transactions",
                column: "block_time");

            migrationBuilder.CreateIndex(
                name: "ix_transactions_chain_id_tx_hash",
                table: "transactions",
                columns: new[] { "chain_id", "tx_hash" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_transactions_from_address_id",
                table: "transactions",
                column: "from_address_id");

            migrationBuilder.CreateIndex(
                name: "ix_transactions_to_address_id",
                table: "transactions",
                column: "to_address_id");

            migrationBuilder.CreateIndex(
                name: "ix_transfer_sources_snapshot_id",
                table: "transfer_sources",
                column: "snapshot_id");

            migrationBuilder.CreateIndex(
                name: "ix_transfers_asset_id",
                table: "transfers",
                column: "asset_id");

            migrationBuilder.CreateIndex(
                name: "ix_transfers_from_address_id_block_time",
                table: "transfers",
                columns: new[] { "from_address_id", "block_time" });

            migrationBuilder.CreateIndex(
                name: "ix_transfers_to_address_id_block_time",
                table: "transfers",
                columns: new[] { "to_address_id", "block_time" });

            migrationBuilder.CreateIndex(
                name: "ix_transfers_transaction_id_kind_ordinal",
                table: "transfers",
                columns: new[] { "transaction_id", "kind", "ordinal" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "transfer_sources");

            migrationBuilder.DropTable(
                name: "fetch_snapshots");

            migrationBuilder.DropTable(
                name: "transfers");

            migrationBuilder.DropTable(
                name: "assets");

            migrationBuilder.DropTable(
                name: "transactions");

            migrationBuilder.DropTable(
                name: "addresses");

            migrationBuilder.DropTable(
                name: "chains");
        }
    }
}
