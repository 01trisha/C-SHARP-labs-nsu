using Microsoft.EntityFrameworkCore;

namespace SkipMaster.Data;

public sealed class SemesterDbContext(DbContextOptions<SemesterDbContext> options) : DbContext(options)
{
    public DbSet<SemesterRow> Semesters => Set<SemesterRow>();
    public DbSet<TeacherRuleRow> TeacherRules => Set<TeacherRuleRow>();
    public DbSet<SimulationDayRow> Days => Set<SimulationDayRow>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        var semesters = model.Entity<SemesterRow>();
        semesters.ToTable("semesters");
        semesters.HasKey(row => row.Id).HasName("semesters_pkey");
        semesters.Property(row => row.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        semesters.Property(row => row.Seed).HasColumnName("seed");

        var rules = model.Entity<TeacherRuleRow>();
        rules.ToTable("teacher_rules", table =>
        {
            table.HasCheckConstraint("teacher_rules_subject_check", "subject between 0 and 5");
            table.HasCheckConstraint("teacher_rules_subject_a_check", "subject_a between 0 and 5");
            table.HasCheckConstraint("teacher_rules_subject_b_check", "subject_b between 0 and 5");
            table.HasCheckConstraint("teacher_rules_check", """
                (kind = 'random' and subject_a is null and subject_b is null) or
                (kind = 'follow' and subject_a is not null and subject_b is null) or
                (kind = 'xor' and subject_a is not null and subject_b is not null and subject_a <> subject_b)
                """);
        });
        rules.HasKey(row => new { row.SemesterId, row.Subject }).HasName("teacher_rules_pkey");
        rules.Property(row => row.SemesterId).HasColumnName("semester_id");
        rules.Property(row => row.Subject).HasColumnName("subject");
        rules.Property(row => row.Kind).HasColumnName("kind");
        rules.Property(row => row.SubjectA).HasColumnName("subject_a");
        rules.Property(row => row.SubjectB).HasColumnName("subject_b");
        semesters.HasMany(row => row.Rules).WithOne()
            .HasForeignKey(row => row.SemesterId).HasConstraintName("teacher_rules_semester_id_fkey")
            .OnDelete(DeleteBehavior.NoAction);

        var days = model.Entity<SimulationDayRow>();
        days.ToTable("simulation_days", table =>
        {
            table.HasCheckConstraint("simulation_days_day_check", "day between 1 and 100");
            table.HasCheckConstraint("simulation_days_attended_check", "cardinality(attended) = 6");
            table.HasCheckConstraint("simulation_days_asked_check", "cardinality(asked) = 6");
            table.HasCheckConstraint("simulation_days_total_pleasure_check", "total_pleasure >= 0");
            table.HasCheckConstraint("simulation_days_expelled_on_check", "expelled_on between 0 and 5");
        });
        days.HasKey(row => new { row.SemesterId, row.Day }).HasName("simulation_days_pkey");
        days.Property(row => row.SemesterId).HasColumnName("semester_id");
        days.Property(row => row.Day).HasColumnName("day");
        days.Property(row => row.Attended).HasColumnName("attended");
        days.Property(row => row.Asked).HasColumnName("asked");
        days.Property(row => row.TotalPleasure).HasColumnName("total_pleasure");
        days.Property(row => row.ExpelledOn).HasColumnName("expelled_on");
        semesters.HasMany(row => row.Days).WithOne()
            .HasForeignKey(row => row.SemesterId).HasConstraintName("simulation_days_semester_id_fkey")
            .OnDelete(DeleteBehavior.NoAction);
    }
}
