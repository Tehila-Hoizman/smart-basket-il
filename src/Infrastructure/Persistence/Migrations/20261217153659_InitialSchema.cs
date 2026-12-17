using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;
using Pgvector;

#nullable disable

namespace SmartBasket.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261217153659_InitialSchema : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterDatabase()
            .Annotation("Npgsql:PostgresExtension:pg_trgm", ",,")
            .Annotation("Npgsql:PostgresExtension:vector", ",,");

        migrationBuilder.CreateTable(
            name: "chains",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                chain_code = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: false),
                name = table.Column<string>(type: "text", nullable: false),
                portal_url = table.Column<string>(type: "text", nullable: true),
                last_fetch_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                last_fetch_status = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_chains", x => x.id);
                table.CheckConstraint("ck_chains_chain_code_13_digits", "chain_code ~ '^[0-9]{13}$'");
            });

        migrationBuilder.CreateTable(
            name: "products",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                barcode = table.Column<string>(type: "text", nullable: true),
                canonical_name = table.Column<string>(type: "text", nullable: false),
                brand = table.Column<string>(type: "text", nullable: true),
                unit = table.Column<string>(type: "text", nullable: true),
                unit_size = table.Column<decimal>(type: "numeric(10,3)", precision: 10, scale: 3, nullable: true),
                category = table.Column<string>(type: "text", nullable: true),
                embedding = table.Column<Vector>(type: "vector(768)", nullable: true),
                embedding_model = table.Column<string>(type: "text", nullable: true),
                embedding_dimensions = table.Column<short>(type: "smallint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_products", x => x.id);
                table.CheckConstraint("ck_products_embedding_metadata", "(embedding IS NULL) = (embedding_model IS NULL) AND (embedding IS NULL) = (embedding_dimensions IS NULL)");
            });

        migrationBuilder.CreateTable(
            name: "stores",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                chain_id = table.Column<int>(type: "integer", nullable: false),
                store_code = table.Column<int>(type: "integer", nullable: false),
                sub_chain_code = table.Column<int>(type: "integer", nullable: true),
                internal_code = table.Column<int>(type: "integer", nullable: true),
                name = table.Column<string>(type: "text", nullable: false),
                city_code = table.Column<int>(type: "integer", nullable: true),
                address = table.Column<string>(type: "text", nullable: true),
                lat = table.Column<double>(type: "double precision", nullable: true),
                lng = table.Column<double>(type: "double precision", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_stores", x => x.id);
                table.ForeignKey(
                    name: "fk_stores_chains_chain_id",
                    column: x => x.chain_id,
                    principalTable: "chains",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "chain_items",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                chain_id = table.Column<int>(type: "integer", nullable: false),
                item_code = table.Column<string>(type: "text", nullable: false),
                raw_name = table.Column<string>(type: "text", nullable: false),
                manufacturer = table.Column<string>(type: "text", nullable: true),
                product_id = table.Column<int>(type: "integer", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_chain_items", x => x.id);
                table.ForeignKey(
                    name: "fk_chain_items_chains_chain_id",
                    column: x => x.chain_id,
                    principalTable: "chains",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_chain_items_products_product_id",
                    column: x => x.product_id,
                    principalTable: "products",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "ingest_runs",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                chain_id = table.Column<int>(type: "integer", nullable: false),
                store_id = table.Column<int>(type: "integer", nullable: true),
                file_type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                file_name = table.Column<string>(type: "text", nullable: false),
                published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                fetched_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                rows_read = table.Column<int>(type: "integer", nullable: false),
                rows_failed = table.Column<int>(type: "integer", nullable: false),
                status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_ingest_runs", x => x.id);
                table.CheckConstraint("ck_ingest_runs_file_type", "file_type IN ('Stores', 'PriceFull', 'Price', 'PromoFull', 'Promo')");
                table.CheckConstraint("ck_ingest_runs_status", "status IN ('Running', 'Succeeded', 'Failed', 'Skipped')");
                table.ForeignKey(
                    name: "fk_ingest_runs_chains_chain_id",
                    column: x => x.chain_id,
                    principalTable: "chains",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_ingest_runs_stores_store_id",
                    column: x => x.store_id,
                    principalTable: "stores",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "prices",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                chain_item_id = table.Column<int>(type: "integer", nullable: false),
                store_id = table.Column<int>(type: "integer", nullable: false),
                price = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                unit_price = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: true),
                valid_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                price_update_time = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                source_file = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_prices", x => x.id);
                table.ForeignKey(
                    name: "fk_prices_chain_items_chain_item_id",
                    column: x => x.chain_item_id,
                    principalTable: "chain_items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_prices_stores_store_id",
                    column: x => x.store_id,
                    principalTable: "stores",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_chain_items_chain_id_item_code",
            table: "chain_items",
            columns: new[] { "chain_id", "item_code" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_chain_items_product_id",
            table: "chain_items",
            column: "product_id");

        migrationBuilder.CreateIndex(
            name: "ix_chain_items_raw_name",
            table: "chain_items",
            column: "raw_name")
            .Annotation("Npgsql:IndexMethod", "gin")
            .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

        migrationBuilder.CreateIndex(
            name: "ix_chains_chain_code",
            table: "chains",
            column: "chain_code",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_chains_name",
            table: "chains",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_ingest_runs_chain_id_published_at",
            table: "ingest_runs",
            columns: new[] { "chain_id", "published_at" },
            descending: new[] { false, true });

        migrationBuilder.CreateIndex(
            name: "ix_ingest_runs_store_id_file_type_published_at",
            table: "ingest_runs",
            columns: new[] { "store_id", "file_type", "published_at" },
            descending: new[] { false, false, true });

        migrationBuilder.CreateIndex(
            name: "ix_prices_chain_item_id_store_id_valid_from",
            table: "prices",
            columns: new[] { "chain_item_id", "store_id", "valid_from" },
            unique: true,
            descending: new[] { false, false, true });

        migrationBuilder.CreateIndex(
            name: "ix_prices_store_id",
            table: "prices",
            column: "store_id");

        migrationBuilder.CreateIndex(
            name: "ix_stores_chain_id_store_code",
            table: "stores",
            columns: new[] { "chain_id", "store_code" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_stores_city_code",
            table: "stores",
            column: "city_code");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ingest_runs");

        migrationBuilder.DropTable(
            name: "prices");

        migrationBuilder.DropTable(
            name: "chain_items");

        migrationBuilder.DropTable(
            name: "stores");

        migrationBuilder.DropTable(
            name: "products");

        migrationBuilder.DropTable(
            name: "chains");

        migrationBuilder.AlterDatabase()
            .OldAnnotation("Npgsql:PostgresExtension:pg_trgm", ",,")
            .OldAnnotation("Npgsql:PostgresExtension:vector", ",,");
    }
}
