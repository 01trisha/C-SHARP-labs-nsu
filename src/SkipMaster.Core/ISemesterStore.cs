namespace SkipMaster.Core;

public interface ISemesterStore
{
    Task InitializeAsync(CancellationToken cancellationToken = default);
    Task<long> CreateAsync(int seed, IReadOnlyList<ITeacherRule> rules, CancellationToken cancellationToken = default);
    Task SaveDayAsync(long semesterId, DayOutcome day);
    Task<SavedSemester?> LoadUnfinishedAsync(CancellationToken cancellationToken = default);
}
