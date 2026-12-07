namespace SkipMaster.Core;

//один прогон по дням: каждый PlayDay — это один день, состояние живёт между днями
public sealed class SimulationSession
{
    private readonly IReadOnlyList<ITeacherRule> _rules;
    private readonly ISkipStrategy _strategy;
    private readonly StudentHistory _history = new();
    private bool[] _yesterday = new bool[Subjects.Count]; //в первый день вчера никого не спрашивали

    public SimulationSession(IReadOnlyList<ITeacherRule> rules, ISkipStrategy strategy)
    {
        if (rules.Count != Subjects.Count)
            throw new ArgumentException($"Нужно ровно {Subjects.Count} правил — по одному на предмет.", nameof(rules));

        _rules = rules;
        _strategy = strategy;
    }

    public int Day { get; private set; }
    public int TotalPleasure { get; private set; }
    public int SkippedClasses { get; private set; }
    public bool Expelled { get; private set; }
    public int? ExpelledOnDay { get; private set; }
    public Subject? ExpelledOn { get; private set; }

    public IReadOnlyList<bool> Yesterday => _yesterday;
    public IReadOnlyStudentHistory History => _history;
    public double AveragePerDay => Day == 0 ? 0 : (double)TotalPleasure / Day;

    public static SimulationSession Restore(
        IReadOnlyList<ITeacherRule> rules, ISkipStrategy strategy, IEnumerable<DayOutcome> savedDays)
    {
        var session = new SimulationSession(rules, strategy);
        foreach (var day in savedDays)
        {
            if (session.Expelled || day.Day != session.Day + 1)
                throw new InvalidOperationException("нарушен порядок сохранённых дней");

            //стратегия учится перед каждым днём, поэтому даём ей ту же историю
            strategy.DecideDay(day.Day, session.History);
            session.ApplyDay(day);
        }

        return session;
    }

    public DayOutcome PlayDay()
    {
        if (Expelled)
            throw new InvalidOperationException("Студент уже вылетел, дальше дни не идут.");

        int day = Day + 1;
        bool[] attend = _strategy.DecideDay(day, _history);
        if (attend is null || attend.Length != Subjects.Count)
            throw new InvalidOperationException($"Стратегия «{_strategy.Name}» должна вернуть массив из {Subjects.Count} решений.");

        //преподы решают спрашивать ли
        var asked = new bool[Subjects.Count];
        for (int i = 0; i < asked.Length; i++)
            asked[i] = _rules[i].ShouldAsk(_yesterday);

        Subject? expelledOn = null;
        foreach (var subject in Subjects.All)
        {
            if (!attend[(int)subject] && asked[(int)subject])
            {
                expelledOn = subject;
                break;
            }
        }

        int pleasure = expelledOn is null ? TotalPleasure + 1 + attend.Count(a => !a) : 0;
        var outcome = new DayOutcome(day, attend, asked, pleasure, expelledOn);
        ApplyDay(outcome);
        return outcome;
    }

    private void ApplyDay(DayOutcome day)
    {
        Day = day.Day;
        TotalPleasure = day.TotalPleasure;
        if (day.ExpelledOn is Subject subject)
        {
            Expelled = true;
            ExpelledOnDay = day.Day;
            ExpelledOn = subject;
            return;
        }

        _history.Record(day.Day, day.Attended, day.Asked);
        SkippedClasses += day.Attended.Count(a => !a);
        _yesterday = day.Asked;
    }
}
