namespace SkipMaster.Core;

//что было за день, массивы по индексу предмета
public sealed record DayOutcome(int Day, bool[] Attended, bool[] Asked, int TotalPleasure, Subject? ExpelledOn);

public sealed record SemesterResult(
    int TotalPleasure,
    int DaysInSemester,
    int DaysPlayed,
    int SkippedClasses,
    bool Expelled,
    int? ExpelledOnDay,
    Subject? ExpelledOn)
{
    public double AveragePerDay => (double)TotalPleasure / DaysInSemester;
}

//гоняет семестр: спросил стратегию, применил правила, посчитал
public sealed class SemesterSimulator
{
    public const int DefaultDays = 100;

    private readonly IReadOnlyList<ITeacherRule> _rules;
    private readonly int _days;

    public SemesterSimulator(IReadOnlyList<ITeacherRule> rules, int days = DefaultDays)
    {
        if (rules.Count != Subjects.Count)
            throw new ArgumentException($"Нужно ровно {Subjects.Count} правил — по одному на предмет.", nameof(rules));

        _rules = rules;
        _days = days;
    }

    public SemesterResult Run(ISkipStrategy strategy, Action<DayOutcome>? onDayCompleted = null)
    {
        //сам день считает SimulationSession, тут только крутим его _days раз
        var session = new SimulationSession(_rules, strategy);
        while (session.Day < _days && !session.Expelled)
        {
            DayOutcome outcome = session.PlayDay();
            onDayCompleted?.Invoke(outcome);
        }

        return new SemesterResult(
            session.TotalPleasure,
            _days,
            session.Day,
            session.SkippedClasses,
            session.Expelled,
            session.ExpelledOnDay,
            session.ExpelledOn);
    }
}
