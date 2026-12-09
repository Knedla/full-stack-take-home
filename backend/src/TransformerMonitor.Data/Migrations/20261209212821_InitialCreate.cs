using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TransformerMonitor.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:pg_trgm", ",,");

            migrationBuilder.CreateTable(
                name: "import_files",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    file_name = table.Column<string>(type: "text", nullable: false),
                    sha256 = table.Column<byte[]>(type: "bytea", nullable: false),
                    started_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    finished_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    error = table.Column<string>(type: "text", nullable: true),
                    first_reading_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    last_reading_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_import_files", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "transformers",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    region = table.Column<string>(type: "text", nullable: true),
                    health = table.Column<short>(type: "smallint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_transformers", x => x.id);
                    table.CheckConstraint("ck_transformers_health", "health IN (1, 2, 3, 4, 5)");
                });

            migrationBuilder.CreateTable(
                name: "import_issues",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    import_file_id = table.Column<int>(type: "integer", nullable: false),
                    item_no = table.Column<int>(type: "integer", nullable: false),
                    asset_id = table.Column<int>(type: "integer", nullable: true),
                    reason = table.Column<short>(type: "smallint", nullable: false),
                    occurrences = table.Column<int>(type: "integer", nullable: false),
                    example = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_import_issues", x => x.id);
                    table.CheckConstraint("ck_import_issues_reason", "reason IN (100, 101, 102, 103, 104, 105, 200, 201, 202, 203, 204, 205, 206, 207)");
                    table.ForeignKey(
                        name: "fk_import_issues_import_files_import_file_id",
                        column: x => x.import_file_id,
                        principalTable: "import_files",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_import_files_sha256",
                table: "import_files",
                column: "sha256",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_import_issues_import_file_id_item_no_reason",
                table: "import_issues",
                columns: new[] { "import_file_id", "item_no", "reason" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_transformers_health_id",
                table: "transformers",
                columns: new[] { "health", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_transformers_name_id",
                table: "transformers",
                columns: new[] { "name", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_transformers_name_trgm",
                table: "transformers",
                column: "name")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_transformers_region_id",
                table: "transformers",
                columns: new[] { "region", "id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "import_issues");

            migrationBuilder.DropTable(
                name: "transformers");

            migrationBuilder.DropTable(
                name: "import_files");
        }
    }
}
