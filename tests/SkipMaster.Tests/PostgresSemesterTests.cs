using Npgsql;
using SkipMaster.Core;
using SkipMaster.HostApp.Services;
using SkipMaster.Strategy;

namespace SkipMaster.Tests;

public sealed class PostgresFactAttribute : FactAttribute
{
    public const string ConnectionVariable = "SKIPMASTER_TEST_POSTGRES";

    public PostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ConnectionVariable)))
            Skip = $"задайте {ConnectionVariable} для тестов с postgresql";
    }
}

public sealed class PostgresSemesterTests : IAsyncLifetime
{
    private readonly string _schema = $"skipmaster_test_{Guid.NewGuid():N}";
    private NpgsqlDataSource _dataSource = null!;
    private PostgresSemesterStore _store = null!;

    public async Task InitializeAsync()
    {
        var connectionString = new NpgsqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable(PostgresFactAttribute.ConnectionVariable))
        {
            SearchPath = _schema
        };
        _dataSource = NpgsqlDataSource.Create(connectionString.ConnectionString);
        await using var command = _dataSource.CreateCommand($"create schema {_schema}");
        await command.ExecuteNonQueryAsync();
        _store = new PostgresSemesterStore(_dataSource);
        await _store.InitializeAsync();
    }

    public async Task DisposeAsync()
    {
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

        await using var command = _dataSource.CreateCommand("""
            select day, total_pleasure, expelled_on from simulation_days
            where semester_id = $1 order by day desc limit 1
            """);
        command.Parameters.Add(new() { Value = expelledId });
        await using (var reader = await command.ExecuteReaderAsync())
        {
            Assert.True(await reader.ReadAsync());
            Assert.Equal(expelled.Day, reader.GetInt32(0));
            Assert.Equal(0, reader.GetInt32(1));
            Assert.Equal(expelled.ExpelledOn, (Subject)reader.GetInt32(2));
        }

        var saved = Assert.IsType<SavedSemester>(await _store.LoadUnfinishedAsync());
        Assert.Equal(unfinishedId, saved.Id);
        Assert.Empty(saved.Days);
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
