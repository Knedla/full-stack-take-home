using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using TransformerMonitor.Data.Entities;
using TransformerMonitor.Data.Partitions;
using static System.FormattableString;

namespace TransformerMonitor.Tests.Data;

// The rules of voltage_days, on months that VoltagePartitions made, as in production.
public class VoltageDaysTableTests(PostgresFixture postgres) : DatabaseTest(postgres)
{
    // Readings with decimals. As real they are 33012.69921875, 33005.1015625 and 32998.3984375.
    private const float H0 = 33012.7f, H1 = 33005.1f, H2 = 32998.4f;

    // Their day sums, added in double precision, so they are exact.
    // Added as real, they would be 66011.09375 and 99016.1953125.
    private const double SumH0H2 = 66011.09765625, SumH0H1H2 = 99016.19921875;

    // The day of every row here: the first of the one month InitializeAsync creates from OldestMonth.
    private static readonly DateOnly TestDay = new(2026, 12, 1);

    // The one transformer InitializeAsync adds: AddTransformersAsync numbers them from 1.
    private const int TestTransformerId = 1;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        var options = new PartitionOptions { OldestMonth = TestDay };
        await using (var db = NewContext())
            await new VoltagePartitions(db, options, new FakeTimeProvider(Utc(2026, 12, 11))).CreateMissingAsync(Ct);
        await AddTransformersAsync(1);
    }

    [Fact]
    public async Task The_day_values_skip_a_missing_hour_and_follow_when_it_is_filled()
    {
        await ExecuteAsync(Invariant($"INSERT INTO voltage_days (transformer_id, day, voltages) VALUES ({TestTransformerId}, '{TestDay:O}', '{{{H0},NULL,{H2}}}')"));
        Assert.Equal((SumH0H2, H2, H0, (short)2), await DayValuesAsync());

        await ExecuteAsync(Invariant($"UPDATE voltage_days SET voltages[2] = {H1} WHERE transformer_id = {TestTransformerId} AND day = '{TestDay:O}'"));
        Assert.Equal((SumH0H1H2, H2, H0, (short)3), await DayValuesAsync());
    }

    [Theory]
    [InlineData("'{NULL,NULL}'", PostgresErrorCodes.NotNullViolation)]                 // no reading: no day values
    [InlineData("'{}'", PostgresErrorCodes.NotNullViolation)]
    [InlineData("'[0:1]={33000,33001}'", PostgresErrorCodes.CheckViolation)]           // hour 0 is voltages[1]
    [InlineData("array_fill(33000::real, ARRAY[25])", PostgresErrorCodes.CheckViolation)] // a day has 24 hours
    public async Task A_day_without_a_reading_or_with_other_hours_is_refused(string voltages, string sqlState)
    {
        var e = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(
            $"INSERT INTO voltage_days (transformer_id, day, voltages) VALUES ({TestTransformerId}, '{TestDay:O}', {voltages})"));
        Assert.Equal(sqlState, e.SqlState);
    }

    [Fact]
    public async Task A_day_needs_a_known_transformer_and_a_month_that_exists()
    {
        // A transformer InitializeAsync did not add.
        var unknown = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(
            $"INSERT INTO voltage_days (transformer_id, day, voltages) VALUES ({TestTransformerId + 1}, '{TestDay:O}', '{{33000}}')"));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, unknown.SqlState);

        // The day before TestDay is in the month before OldestMonth, which has no partition.
        var noMonth = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(
            $"INSERT INTO voltage_days (transformer_id, day, voltages) VALUES ({TestTransformerId}, '{TestDay.AddDays(-1):O}', '{{33000}}')"));
        Assert.Equal(PostgresErrorCodes.CheckViolation, noMonth.SqlState);
    }

    [Fact]
    public async Task Through_EF_Voltages_h_is_the_reading_at_hour_h_and_the_day_values_come_back()
    {
        var day = new VoltageDay { TransformerId = TestTransformerId, Day = TestDay, Voltages = [H0, null, H2] };
        await using (var db = NewContext())
        {
            db.VoltageDays.Add(day);
            await db.SaveChangesAsync(Ct);
        }

        // EF reads the day values back when it writes the row.
        Assert.Equal((SumH0H2, H2, H0, (short)2), (day.VoltageSum, day.VoltageMin, day.VoltageMax, day.ReadingCount));
        // In SQL the reading at hour h is voltages[h + 1].
        Assert.Equal(H0, await ScalarAsync<float>("SELECT voltages[1] FROM voltage_days"));
        Assert.True(await ScalarAsync<bool>("SELECT voltages[2] IS NULL FROM voltage_days"));
        Assert.Equal(H2, await ScalarAsync<float>("SELECT voltages[3] FROM voltage_days"));

        await using (var db = NewContext())
        {
            var stored = await db.VoltageDays.SingleAsync(Ct);
            Assert.Equal(day.Voltages, stored.Voltages);

            stored.Voltages[1] = H1;
            await db.SaveChangesAsync(Ct);
            Assert.Equal((SumH0H1H2, H2, H0, (short)3), (stored.VoltageSum, stored.VoltageMin, stored.VoltageMax, stored.ReadingCount));
        }
    }

    private async Task<(double Sum, float Min, float Max, short Count)> DayValuesAsync()
    {
        await using var connection = await OpenConnectionAsync();
        await using var command = new NpgsqlCommand(
            $"SELECT voltage_sum, voltage_min, voltage_max, reading_count FROM voltage_days WHERE transformer_id = {TestTransformerId} AND day = '{TestDay:O}'",
            connection);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        Assert.True(await reader.ReadAsync(Ct));
        return (reader.GetDouble(0), reader.GetFloat(1), reader.GetFloat(2), reader.GetInt16(3));
    }
}
