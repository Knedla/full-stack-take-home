using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TransformerMonitor.Data.Migrations
{
    /// <inheritdoc />
    public partial class CaseInsensitiveTextAndCoveringIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_transformers_health_id",
                table: "transformers");

            migrationBuilder.DropIndex(
                name: "ix_transformers_name_id",
                table: "transformers");

            migrationBuilder.DropIndex(
                name: "ix_transformers_region_id",
                table: "transformers");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:CollationDefinition:case_insensitive", "und-u-ks-level2,und-u-ks-level2,icu,False")
                .Annotation("Npgsql:PostgresExtension:pg_trgm", ",,")
                .OldAnnotation("Npgsql:PostgresExtension:pg_trgm", ",,");

            migrationBuilder.AlterColumn<string>(
                name: "region",
                table: "transformers",
                type: "text",
                nullable: true,
                collation: "case_insensitive",
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "name",
                table: "transformers",
                type: "text",
                nullable: true,
                collation: "case_insensitive",
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_transformers_health_id",
                table: "transformers",
                columns: new[] { "health", "id" })
                .Annotation("Npgsql:IndexInclude", new[] { "name", "region" });

            migrationBuilder.CreateIndex(
                name: "ix_transformers_name_id",
                table: "transformers",
                columns: new[] { "name", "id" })
                .Annotation("Npgsql:IndexInclude", new[] { "region", "health" });

            migrationBuilder.CreateIndex(
                name: "ix_transformers_region_id",
                table: "transformers",
                columns: new[] { "region", "id" })
                .Annotation("Npgsql:IndexInclude", new[] { "name", "health" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_transformers_health_id",
                table: "transformers");

            migrationBuilder.DropIndex(
                name: "ix_transformers_name_id",
                table: "transformers");

            migrationBuilder.DropIndex(
                name: "ix_transformers_region_id",
                table: "transformers");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:pg_trgm", ",,")
                .OldAnnotation("Npgsql:CollationDefinition:case_insensitive", "und-u-ks-level2,und-u-ks-level2,icu,False")
                .OldAnnotation("Npgsql:PostgresExtension:pg_trgm", ",,");

            migrationBuilder.AlterColumn<string>(
                name: "region",
                table: "transformers",
                type: "text",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true,
                oldCollation: "case_insensitive");

            migrationBuilder.AlterColumn<string>(
                name: "name",
                table: "transformers",
                type: "text",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true,
                oldCollation: "case_insensitive");

            migrationBuilder.CreateIndex(
                name: "ix_transformers_health_id",
                table: "transformers",
                columns: new[] { "health", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_transformers_name_id",
                table: "transformers",
                columns: new[] { "name", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_transformers_region_id",
                table: "transformers",
                columns: new[] { "region", "id" });
        }
    }
}
