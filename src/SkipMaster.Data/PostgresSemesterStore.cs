using System.Data;
using Microsoft.EntityFrameworkCore;
using SkipMaster.Core;

namespace SkipMaster.Data;

public sealed class PostgresSemesterStore(IDbContextFactory<SemesterDbContext> factory) : ISemesterStore
{
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        await db.Database.MigrateAsync(cancellationToken);
    }

    public async Task<long> CreateAsync(
        int seed, IReadOnlyList<ITeacherRule> rules, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var semester = new SemesterRow { Seed = seed };
        foreach (var subject in Subjects.All)
        {
            var rule = SavedRule.From(rules[(int)subject]);
            semester.Rules.Add(new TeacherRuleRow
            {
                Subject = subject,
                Kind = rule.Kind,
                SubjectA = rule.A,
                SubjectB = rule.B
            });
        }

        db.Semesters.Add(semester);
        await db.SaveChangesAsync(cancellationToken);
        return semester.Id;
    }

    public async Task SaveDayAsync(long semesterId, DayOutcome day)
    {
        await using var db = await factory.CreateDbContextAsync();
        db.Days.Add(new SimulationDayRow
        {
            SemesterId = semesterId,
            Day = day.Day,
            Attended = day.Attended,
            Asked = day.Asked,
            TotalPleasure = day.TotalPleasure,
            ExpelledOn = day.ExpelledOn
        });
        await db.SaveChangesAsync();
    }

    public async Task<SavedSemester?> LoadUnfinishedAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.RepeatableRead, cancellationToken);

        var semester = await db.Semesters
            .AsNoTracking()
            .Where(s => !s.Days.Any(d => d.Day == SemesterSimulator.DefaultDays || d.ExpelledOn != null))
            .OrderByDescending(s => s.Id)
            .Include(s => s.Rules.OrderBy(r => r.Subject))
            .Include(s => s.Days.OrderBy(d => d.Day))
            .AsSplitQuery()
            .FirstOrDefaultAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        if (semester is null)
            return null;

        var rules = semester.Rules.Select(r => new SavedRule(r.Kind, r.SubjectA, r.SubjectB)).ToArray();
        var days = semester.Days.Select(d => new DayOutcome(d.Day, d.Attended, d.Asked, d.TotalPleasure, d.ExpelledOn))
            .ToArray();
        return new SavedSemester(semester.Id, semester.Seed, rules, days);
    }
}
