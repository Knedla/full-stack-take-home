using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TransformerMonitor.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddImportTracking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_import_issues_reason",
                table: "import_issues");

            migrationBuilder.DropColumn(
                name: "occurrences",
                table: "import_issues");

            // Not a rename, as EF scaffolded it: example held one case of the problem, resolution names the resolver.
            migrationBuilder.DropColumn(
                name: "example",
                table: "import_issues");

            migrationBuilder.AlterColumn<string>(
                name: "name",
                table: "transformers",
                type: "text",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.AlterColumn<short>(
                name: "health",
                table: "transformers",
                type: "smallint",
                nullable: true,
                oldClrType: typeof(short),
                oldType: "smallint");

            migrationBuilder.AddColumn<string>(
                name: "value",
                table: "import_issues",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "resolution",
                table: "import_issues",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "items_done",
                table: "import_files",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "processed_file_name",
                table: "import_files",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "readings_added",
                table: "import_files",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "readings_conflicting",
                table: "import_files",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "readings_same",
                table: "import_files",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.CreateTable(
                name: "import_conflicts",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    import_file_id = table.Column<int>(type: "integer", nullable: false),
                    item_no = table.Column<int>(type: "integer", nullable: false),
                    transformer_id = table.Column<int>(type: "integer", nullable: false),
                    at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    reason = table.Column<short>(type: "smallint", nullable: false),
                    resolution = table.Column<string>(type: "text", nullable: false),
                    kept_voltage = table.Column<float>(type: "real", nullable: false),
                    rejected_voltage = table.Column<float>(type: "real", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_import_conflicts", x => x.id);
                    table.CheckConstraint("ck_import_conflicts_reason", "reason IN (206, 207)");
                    table.ForeignKey(
                        name: "fk_import_conflicts_import_files_import_file_id",
                        column: x => x.import_file_id,
                        principalTable: "import_files",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "import_reading_issues",
                columns: table => new
                {
                    import_file_id = table.Column<int>(type: "integer", nullable: false),
                    item_no = table.Column<int>(type: "integer", nullable: false),
                    reading_no = table.Column<int>(type: "integer", nullable: false),
                    reason = table.Column<short>(type: "smallint", nullable: false),
                    asset_id = table.Column<int>(type: "integer", nullable: false),
                    at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    value = table.Column<string>(type: "text", nullable: true),
                    resolution = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_import_reading_issues", x => new { x.import_file_id, x.item_no, x.reading_no, x.reason });
                    table.CheckConstraint("ck_import_reading_issues_reason", "reason IN (200, 201, 202, 203, 204, 205, 208, 209, 210)");
                    table.ForeignKey(
                        name: "fk_import_reading_issues_import_files_import_file_id",
                        column: x => x.import_file_id,
                        principalTable: "import_files",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_import_issues_reason",
                table: "import_issues",
                sql: "reason IN (100, 101, 102, 103, 104, 105, 106, 107)");

            migrationBuilder.CreateIndex(
                name: "ix_import_conflicts_import_file_id",
                table: "import_conflicts",
                column: "import_file_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "import_conflicts");

            migrationBuilder.DropTable(
                name: "import_reading_issues");

            migrationBuilder.DropCheckConstraint(
                name: "ck_import_issues_reason",
                table: "import_issues");

            migrationBuilder.DropColumn(
                name: "value",
                table: "import_issues");

            migrationBuilder.DropColumn(
                name: "items_done",
                table: "import_files");

            migrationBuilder.DropColumn(
                name: "processed_file_name",
                table: "import_files");

            migrationBuilder.DropColumn(
                name: "readings_added",
                table: "import_files");

            migrationBuilder.DropColumn(
                name: "readings_conflicting",
                table: "import_files");

            migrationBuilder.DropColumn(
                name: "readings_same",
                table: "import_files");

            migrationBuilder.DropColumn(
                name: "resolution",
                table: "import_issues");

            migrationBuilder.AlterColumn<string>(
                name: "name",
                table: "transformers",
                type: "text",
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true);

            migrationBuilder.AlterColumn<short>(
                name: "health",
                table: "transformers",
                type: "smallint",
                nullable: false,
                defaultValue: (short)0,
                oldClrType: typeof(short),
                oldType: "smallint",
                oldNullable: true);

            migrationBuilder.AddColumn<int>(
                name: "occurrences",
                table: "import_issues",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "example",
                table: "import_issues",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddCheckConstraint(
                name: "ck_import_issues_reason",
                table: "import_issues",
                sql: "reason IN (100, 101, 102, 103, 104, 105, 200, 201, 202, 203, 204, 205, 206, 207)");
        }
    }
}
