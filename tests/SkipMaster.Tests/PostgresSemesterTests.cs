using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SkipMaster.Core;
using SkipMaster.Data;
using SkipMaster.HostApp;
using SkipMaster.HostApp.Services;
using SkipMaster.Strategy;

namespace SkipMaster.Tests;

public sealed class PostgresFactAttribute : FactAttribute
{
    public const string ConnectionVariable = "SKIPMASTER_TEST_POSTGRES";

    internal static string? ConnectionString =>
        Environment.GetEnvironmentVariable(ConnectionVariable) ?? DotEnv.Read(ConnectionVariable);

    public PostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(ConnectionString))
            Skip = $"задайте {ConnectionVariable} в .env для тестов с postgresql";
    }
}

public sealed class PostgresSemesterTests : IAsyncLifetime
{
    private readonly string _schema = $"skipmaster_test_{Guid.NewGuid():N}";
    private NpgsqlDataSource _dataSource = null!;
    private ServiceProvider? _services;
    private IDbContextFactory<SemesterDbContext> _factory = null!;
    private ISemesterStore _store = null!;

    public async Task InitializeAsync()
    {
        var connectionString = new NpgsqlConnectionStringBuilder(PostgresFactAttribute.ConnectionString)
        {
            SearchPath = _schema
        };
        _dataSource = NpgsqlDataSource.Create(connectionString.ConnectionString);
        await using var command = _dataSource.CreateCommand($"create schema {_schema}");
        await command.ExecuteNonQueryAsync();
        _services = new ServiceCollection()
            .AddDbContextFactory<SemesterDbContext>(options => options.UseNpgsql(connectionString.ConnectionString))
            .AddSingleton<ISemesterStore, PostgresSemesterStore>()
            .BuildServiceProvider();
        _factory = _services.GetRequiredService<IDbContextFactory<SemesterDbContext>>();
        _store = _services.GetRequiredService<ISemesterStore>();
        await _store.InitializeAsync();
    }

    public async Task DisposeAsync()
    {
        if (_services is not null)
            await _services.DisposeAsync();

        if (_dataSource is null)
            return;

        await using (_dataSource)
        {
            await using var command = _dataSource.CreateCommand($"drop schema if exists {_schema} cascade");
            await command.ExecuteNonQueryAsync();
        }
    }

    [PostgresFact]
    public async Task RestoresDayAndContinuesLikeUninterruptedSemester()
    {
        const int seed = 42;
        const int lastSavedDay = 20;
        var rules = RulesFor(seed);
        var original = new SimulationSession(rules, new BayesianSkipStrategy());
        long id = await _store.CreateAsync(seed, rules);
        var played = new List<DayOutcome>();
        for (int i = 0; i < lastSavedDay; i++)
        {
            var day = original.PlayDay();
            played.Add(day);
            await _store.SaveDayAsync(id, day);
        }

        Assert.True(original.SkippedClasses > 0);
        Assert.Contains(rules, rule => rule is RandomRule);
        Assert.Contains(rules, rule => rule is FollowRule);
        Assert.Contains(rules, rule => rule is XorRule);

        var saved = Assert.IsType<SavedSemester>(await _store.LoadUnfinishedAsync());
        Assert.Equal(id, saved.Id);
        Assert.Equal(seed, saved.Seed);
        Assert.Equal(rules.Select(SavedRule.From), saved.Rules);
        Assert.Equal(lastSavedDay, saved.Days.Count);
        for (int i = 0; i < lastSavedDay; i++)
            AssertSameDay(played[i], saved.Days[i]);

        var restored = SimulationSession.Restore(saved.RestoreRules(), new BayesianSkipStrategy(), saved.Days);
        AssertSameProgress(original, restored);
        for (int day = 1; day <= lastSavedDay; day++)
        {
            foreach (var subject in Subjects.All)
            {
                Assert.Equal(original.History.Attended(day, subject), restored.History.Attended(day, subject));
                Assert.Equal(original.History.WasAsked(day, subject), restored.History.WasAsked(day, subject));
            }
        }

        while (!original.Expelled && original.Day < SemesterSimulator.DefaultDays)
            AssertSameDay(original.PlayDay(), restored.PlayDay());

        AssertSameProgress(original, restored);
    }

    [PostgresFact]
    public async Task ResumeSkipsCompletedAndExpelledSemesters()
    {
        const int seed = 42;
        var rules = RulesFor(seed);
        long unfinishedId = await _store.CreateAsync(seed, rules);
        long completedId = await _store.CreateAsync(seed, rules);
        var completed = new SimulationSession(rules, ScriptedStrategy.AlwaysAttend());
        for (int i = 0; i < SemesterSimulator.DefaultDays; i++)
            await _store.SaveDayAsync(completedId, completed.PlayDay());

        rules = RulesFor(seed);
        long expelledId = await _store.CreateAsync(seed, rules);
        var expelled = new SimulationSession(rules, new ScriptedStrategy(_ => Days.All(false)));
        while (!expelled.Expelled)
            await _store.SaveDayAsync(expelledId, expelled.PlayDay());

        await using var db = await _factory.CreateDbContextAsync();
        var lastDay = await db.Days.AsNoTracking().Where(d => d.SemesterId == expelledId)
            .OrderByDescending(d => d.Day).FirstAsync();
        Assert.Equal(expelled.Day, lastDay.Day);
        Assert.Equal(0, lastDay.TotalPleasure);
        Assert.Equal(expelled.ExpelledOn, lastDay.ExpelledOn);

        var saved = Assert.IsType<SavedSemester>(await _store.LoadUnfinishedAsync());
        Assert.Equal(unfinishedId, saved.Id);
        Assert.Empty(saved.Days);
    }

    [PostgresFact]
    public async Task InitialMigrationKeepsExistingSemester()
    {
        const int seed = 42;
        var rules = RulesFor(seed);
        long id = await _store.CreateAsync(seed, rules);
        var day = new SimulationSession(rules, new BayesianSkipStrategy()).PlayDay();
        await _store.SaveDayAsync(id, day);

        //в прежней версии таблицы уже были, а журнала миграций не было
        await using (var db = await _factory.CreateDbContextAsync())
            await db.Database.ExecuteSqlRawAsync("""drop table "__EFMigrationsHistory" """);

        await _store.InitializeAsync();

        var saved = Assert.IsType<SavedSemester>(await _store.LoadUnfinishedAsync());
        Assert.Equal(id, saved.Id);
        Assert.Equal(rules.Select(SavedRule.From), saved.Rules);
        AssertSameDay(day, Assert.Single(saved.Days));
        Assert.True(await _store.CreateAsync(seed, rules) > id);

        await using var check = await _factory.CreateDbContextAsync();
        Assert.Single(await check.Database.GetAppliedMigrationsAsync());
    }

    private static IReadOnlyList<ITeacherRule> RulesFor(int seed) =>
        new TeacherBoard(new SystemRandomSource(seed)).Rules;

    private static void AssertSameDay(DayOutcome expected, DayOutcome actual)
    {
        Assert.Equal(expected.Day, actual.Day);
        Assert.Equal(expected.Attended, actual.Attended);
        Assert.Equal(expected.Asked, actual.Asked);
        Assert.Equal(expected.TotalPleasure, actual.TotalPleasure);
        Assert.Equal(expected.ExpelledOn, actual.ExpelledOn);
    }

    private static void AssertSameProgress(SimulationSession expected, SimulationSession actual)
    {
        Assert.Equal(expected.Day, actual.Day);
        Assert.Equal(expected.TotalPleasure, actual.TotalPleasure);
        Assert.Equal(expected.SkippedClasses, actual.SkippedClasses);
        Assert.Equal(expected.Expelled, actual.Expelled);
        Assert.Equal(expected.ExpelledOnDay, actual.ExpelledOnDay);
        Assert.Equal(expected.ExpelledOn, actual.ExpelledOn);
        Assert.Equal(expected.Yesterday.ToArray(), actual.Yesterday.ToArray());
    }
}
