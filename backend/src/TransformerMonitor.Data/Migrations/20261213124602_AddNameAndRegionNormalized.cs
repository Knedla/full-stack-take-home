using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TransformerMonitor.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddNameAndRegionNormalized : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_import_issues_reason",
                table: "import_issues");

            migrationBuilder.AddCheckConstraint(
                name: "ck_import_issues_reason",
                table: "import_issues",
                sql: "reason IN (100, 101, 102, 103, 104, 105, 106, 107, 108, 109)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_import_issues_reason",
                table: "import_issues");

            migrationBuilder.AddCheckConstraint(
                name: "ck_import_issues_reason",
                table: "import_issues",
                sql: "reason IN (100, 101, 102, 103, 104, 105, 106, 107)");
        }
    }
}
