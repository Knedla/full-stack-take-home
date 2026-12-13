using Microsoft.EntityFrameworkCore;
using TransformerMonitor.Data.Entities;

namespace TransformerMonitor.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    // ConnectionStrings:Default, or ConnectionStrings__Default in the environment. A constant:
    // docker compose, the apps and the design-time factory must all use the same name.
    public const string ConnectionStringName = "Default";

    // ICU collation that ignores case (strength 2: accents still count). On a column, every comparison
    // ignores case, so a plain Contains finds "Oakham" for "oak", and EF escapes %, _ and \ in it.
    private const string CaseInsensitiveCollation = "case_insensitive";

    public DbSet<Transformer> Transformers => Set<Transformer>();
    public DbSet<VoltageDay> VoltageDays => Set<VoltageDay>();
    public DbSet<ImportFile> ImportFiles => Set<ImportFile>();
    public DbSet<ImportIssue> ImportIssues => Set<ImportIssue>();
    public DbSet<ImportReadingIssue> ImportReadingIssues => Set<ImportReadingIssue>();
    public DbSet<ImportConflict> ImportConflicts => Set<ImportConflict>();

    // Where the importer records each reason: 1xx per item, 2xx per reading, and these two per hour.
    private static readonly ImportIssueReason[] ConflictReasons =
        [ImportIssueReason.DuplicateDifferentValue, ImportIssueReason.DiffersFromDatabase];

    // Naming is part of the model, so it is set here and not in every process that uses the context.
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) =>
        optionsBuilder.UseSnakeCaseNamingConvention();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasPostgresExtension("pg_trgm");
        modelBuilder.HasCollation(CaseInsensitiveCollation, locale: "und-u-ks-level2", provider: "icu",
            deterministic: false);

        modelBuilder.Entity<Transformer>(b =>
        {
            b.ToTable(t => t.HasCheckConstraint("ck_transformers_health", EnumCheck<Health>("health")));

            // Id is the assetId from the file, not generated.
            b.Property(x => x.Id).ValueGeneratedNever();

            // Search, filtering and sorting by name and region ignore case, and the region list has each region
            // once. So does the importer's check whether a transformer changed: a name or region that differs
            // only in case is the same.
            b.Property(x => x.Name).UseCollation(CaseInsensitiveCollation);
            b.Property(x => x.Region).UseCollation(CaseInsensitiveCollation);

            // Sorting and filtering in the table; id keeps the order of pages stable. Each index includes the
            // table's other columns, so a page is read from the index alone (index-only scan), also the rows
            // its offset skips.
            b.HasIndex(x => new { x.Name, x.Id }).IncludeProperties(x => new { x.Region, x.Health });
            b.HasIndex(x => new { x.Region, x.Id }).IncludeProperties(x => new { x.Name, x.Health });
            b.HasIndex(x => new { x.Health, x.Id }).IncludeProperties(x => new { x.Name, x.Region });

            // Search by any part of the name (LIKE '%...%', case ignored by the column's collation).
            b.HasIndex(x => x.Name)
                .HasDatabaseName("ix_transformers_name_trgm")
                .HasMethod("gin")
                .HasOperators("gin_trgm_ops");
        });

        modelBuilder.Entity<VoltageDay>(b =>
        {
            // Partitioned table, created with SQL in the AddVoltageDays migration.
            b.ToTable(VoltageDay.TableName, t => t.ExcludeFromMigrations());
            b.HasKey(x => new { x.TransformerId, x.Day });

            // Computed by the database, so EF never writes them.
            b.Property(x => x.VoltageSum).ValueGeneratedOnAddOrUpdate();
            b.Property(x => x.VoltageMin).ValueGeneratedOnAddOrUpdate();
            b.Property(x => x.VoltageMax).ValueGeneratedOnAddOrUpdate();
            b.Property(x => x.ReadingCount).ValueGeneratedOnAddOrUpdate();
        });

        modelBuilder.Entity<ImportFile>(b =>
        {
            b.HasIndex(x => x.Sha256).IsUnique();
        });

        modelBuilder.Entity<ImportIssue>(b =>
        {
            b.ToTable(t => t.HasCheckConstraint("ck_import_issues_reason", EnumCheck("reason", ReasonGroup(1))));
            b.HasOne<ImportFile>().WithMany().HasForeignKey(x => x.ImportFileId);

            // One row per file, item and reason. It starts with the foreign key, so it also
            // serves as its index and reads the issues of one file in order.
            b.HasIndex(x => new { x.ImportFileId, x.ItemNo, x.Reason }).IsUnique();
        });

        modelBuilder.Entity<ImportReadingIssue>(b =>
        {
            b.ToTable(t => t.HasCheckConstraint("ck_import_reading_issues_reason",
                EnumCheck("reason", ReasonGroup(2).Except(ConflictReasons))));
            b.HasOne<ImportFile>().WithMany().HasForeignKey(x => x.ImportFileId);

            // One row per reading and reason, and the only index: it starts with the foreign key, so it also
            // serves as its index and reads the issues of one file in order.
            b.HasKey(x => new { x.ImportFileId, x.ItemNo, x.ReadingNo, x.Reason });
        });

        modelBuilder.Entity<ImportConflict>(b =>
        {
            b.ToTable(t => t.HasCheckConstraint("ck_import_conflicts_reason", EnumCheck("reason", ConflictReasons)));

            // EF also indexes the foreign key, which reads the conflicts of one file.
            b.HasOne<ImportFile>().WithMany().HasForeignKey(x => x.ImportFileId);
        });
    }

    // "column IN (...)" with every value of the enum, or the given ones, so the check follows the enum.
    private static string EnumCheck<TEnum>(string column, IEnumerable<TEnum>? values = null)
        where TEnum : struct, Enum =>
        $"{column} IN ({string.Join(", ", (values ?? Enum.GetValues<TEnum>()).Select(v => Convert.ToInt64(v)))})";

    // The reasons of one hundred: 1 for 1xx, 2 for 2xx.
    private static IEnumerable<ImportIssueReason> ReasonGroup(int hundred) =>
        Enum.GetValues<ImportIssueReason>().Where(reason => (short)reason / 100 == hundred);
}
