using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TransformerMonitor.Data.Migrations
{
    // voltage_days is partitioned by month, which the EF model cannot describe, so the table is
    // created here and excluded from the model's migrations. The monthly partitions are created
    // by code, because they depend on the current date and on the configuration.

    /// <inheritdoc />
    public partial class AddVoltageDays : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // A generated column cannot hold a subquery, so the day values use these functions.
            // sum(real) would add in real (float4) and round the day sum when the readings have decimals,
            // so real_array_sum adds in double precision, as avg(real) does.
            migrationBuilder.Sql("""
                CREATE FUNCTION real_array_sum(real[]) RETURNS double precision
                    LANGUAGE sql IMMUTABLE PARALLEL SAFE AS 'SELECT sum(v::double precision) FROM unnest($1) AS v';
                CREATE FUNCTION real_array_min(real[]) RETURNS real
                    LANGUAGE sql IMMUTABLE PARALLEL SAFE AS 'SELECT min(v) FROM unnest($1) AS v';
                CREATE FUNCTION real_array_max(real[]) RETURNS real
                    LANGUAGE sql IMMUTABLE PARALLEL SAFE AS 'SELECT max(v) FROM unnest($1) AS v';
                """);

            // One row per transformer and UTC day; voltages[h + 1] is the reading at hour h.
            // The NOT NULL day values also refuse a row without any reading.
            migrationBuilder.Sql("""
                CREATE TABLE voltage_days (
                    day            date             NOT NULL,
                    transformer_id integer          NOT NULL,
                    voltage_sum    double precision NOT NULL GENERATED ALWAYS AS (real_array_sum(voltages)) STORED,
                    voltage_min    real             NOT NULL GENERATED ALWAYS AS (real_array_min(voltages)) STORED,
                    voltage_max    real             NOT NULL GENERATED ALWAYS AS (real_array_max(voltages)) STORED,
                    reading_count  smallint         NOT NULL GENERATED ALWAYS AS (cardinality(array_remove(voltages, NULL))) STORED,
                    voltages       real[]           NOT NULL,
                    CONSTRAINT pk_voltage_days PRIMARY KEY (transformer_id, day),
                    CONSTRAINT fk_voltage_days_transformers_transformer_id
                        FOREIGN KEY (transformer_id) REFERENCES transformers (id),
                    CONSTRAINT ck_voltage_days_hours CHECK (array_lower(voltages, 1) = 1 AND array_upper(voltages, 1) <= 24)
                ) PARTITION BY RANGE (day);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Dropping the table also drops its partitions.
            migrationBuilder.Sql("""
                DROP TABLE voltage_days;
                DROP FUNCTION real_array_max(real[]);
                DROP FUNCTION real_array_min(real[]);
                DROP FUNCTION real_array_sum(real[]);
                """);
        }
    }
}
