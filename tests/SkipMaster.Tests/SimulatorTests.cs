using SkipMaster.Core;

namespace SkipMaster.Tests;

public class SimulatorTests
{
    //шесть преподов, которые никогда никого не спрашивают
    private static ITeacherRule[] QuietRules() =>
        Subjects.All.Select(_ => (ITeacherRule)ScriptedRule.Never()).ToArray();

    //все 4 комбинации пришёл или спросили на физике: вылет только при прогулял и спросили
    [Theory]
    [InlineData(true, false, false, 1)]  //был, не спросили — пирожок
    [InlineData(true, true, false, 1)]   //был, спросили — ответил, пирожок
    [InlineData(false, false, false, 2)] //прогулял, не спросили — пирожок + прогул
    [InlineData(false, true, true, 0)]   //прогулял, спросили — вылет, всё в ноль
    public void AttendAndAskCombinations_GiveRightOutcome(bool attend, bool ask, bool expelled, int pleasure)
    {
        var rules = QuietRules();
        rules[(int)Subject.Physics] = new ScriptedRule(ask);
        var attendToday = Days.All(true);
        attendToday[(int)Subject.Physics] = attend;
        var session = new SimulationSession(rules, new ScriptedStrategy(_ => attendToday));

        DayOutcome day = session.PlayDay();

        Assert.Equal(expelled, session.Expelled);
        Assert.Equal(pleasure, session.TotalPleasure);
        Assert.Equal(pleasure, day.TotalPleasure);
        Assert.Equal(expelled ? Subject.Physics : null, day.ExpelledOn);
    }

    //вылет работает на любом из шести предметов, и в исходе указан именно этот предмет
    [Theory]
    [InlineData(Subject.Calculus)]
    [InlineData(Subject.LinearAlgebra)]
    [InlineData(Subject.DiscreteMath)]
    [InlineData(Subject.Programming)]
    [InlineData(Subject.Physics)]
    [InlineData(Subject.English)]
    public void SkipAndAsk_OnAnySubject_Expels(Subject subject)
    {
        var rules = QuietRules();
        rules[(int)subject] = ScriptedRule.Always();
        var session = new SimulationSession(rules, new ScriptedStrategy(_ => Days.AllExcept(subject)));

        session.PlayDay();

        Assert.True(session.Expelled);
        Assert.Equal(subject, session.ExpelledOn);
        Assert.Equal(1, session.ExpelledOnDay);
    }

    //«вчера» для правил = вектор вопросов предыдущего дня (в первый день все false)
    [Fact]
    public void Yesterday_IsAskedVectorOfPreviousDay()
    {
        var rules = new ScriptedRule[]
        {
            new(true, false, true),
            new(false, false, true),
            new(true, true, false),
            new(false, true, false),
            new(false, false, false),
            new(true, true, true)
        };
        //прогуливаем пару, где в этот день не спросят — «вчера» должно учитывать и прогулы
        var session = new SimulationSession(rules, new ScriptedStrategy(_ => Days.AllExcept(Subject.Physics)));

        var asked = Enumerable.Range(0, 3).Select(_ => session.PlayDay().Asked).ToArray();

        foreach (var rule in rules)
        {
            Assert.Equal(Days.All(false), rule.SeenYesterdays[0]); //первый день: вчера никого
            Assert.Equal(asked[0], rule.SeenYesterdays[1]);
            Assert.Equal(asked[1], rule.SeenYesterdays[2]);
        }
        Assert.Equal(asked[2], session.Yesterday);
    }

    //вылет на 4-й день: удовольствие обнуляется, семестр останавливается, дальше дни не обрабатываются
    [Fact]
    public void Expulsion_ResetsPleasureAndStopsSemester()
    {
        var rules = QuietRules();
        var calculus = ScriptedRule.Always();
        rules[(int)Subject.Calculus] = calculus;
        //английский прогуливаем всегда (там не спрашивают), матан начинаем прогуливать с 4-го дня
        var strategy = new ScriptedStrategy(day => day < 4
            ? Days.AllExcept(Subject.English)
            : Days.AllExcept(Subject.English, Subject.Calculus));
        var days = new List<DayOutcome>();

        SemesterResult result = new SemesterSimulator(rules).Run(strategy, days.Add);

        Assert.Equal(6, days[2].TotalPleasure); //до вылета успели накопить 3 дня по 2
        Assert.True(result.Expelled);
        Assert.Equal(4, result.ExpelledOnDay);
        Assert.Equal(Subject.Calculus, result.ExpelledOn);
        Assert.Equal(0, result.TotalPleasure);
        Assert.Equal(0, days[^1].TotalPleasure);
        Assert.Equal(4, result.DaysPlayed);
        //дальше дней нет: ни стратегию, ни преподов больше не спрашивали
        Assert.Equal(4, strategy.Calls);
        Assert.Equal(4, calculus.SeenYesterdays.Count);
        Assert.Equal(4, days.Count);
    }

    //после вылета новый PlayDay() запрещён и бросает исключение
    [Fact]
    public void PlayDay_AfterExpulsion_Throws()
    {
        var rules = QuietRules();
        rules[0] = ScriptedRule.Always();
        var session = new SimulationSession(rules, new ScriptedStrategy(_ => Days.All(false)));
        session.PlayDay();

        Assert.Throws<InvalidOperationException>(() => session.PlayDay());
    }

    //полный семестр без прогулов: 100 дней по одному пирожку, среднее 1.0
    [Fact]
    public void FullSemester_WithoutSkips_GivesOnePerDay()
    {
        var result = new SemesterSimulator(QuietRules()).Run(ScriptedStrategy.AlwaysAttend());

        Assert.False(result.Expelled);
        Assert.Equal(100, result.DaysPlayed);
        Assert.Equal(100, result.TotalPleasure);
        Assert.Equal(1.0, result.AveragePerDay);
    }

    //история студента скрывает исход прогулянных пар (WasAsked = null) и ещё не наступивших дней
    [Fact]
    public void History_HidesOutcomeOfSkippedClasses()
    {
        var rules = QuietRules();
        rules[(int)Subject.Physics] = ScriptedRule.Always();
        var session = new SimulationSession(rules, new ScriptedStrategy(_ => Days.AllExcept(Subject.English)));

        session.PlayDay();

        Assert.True(session.History.Attended(1, Subject.Physics));
        Assert.True(session.History.WasAsked(1, Subject.Physics));
        Assert.False(session.History.Attended(1, Subject.English));
        Assert.Null(session.History.WasAsked(1, Subject.English));
        Assert.Null(session.History.WasAsked(2, Subject.Physics)); //второго дня ещё не было
    }

    //стратегия вернула не 6 решений: сессия бросает исключение
    [Fact]
    public void Strategy_WithWrongAnswerLength_Throws()
    {
        var session = new SimulationSession(QuietRules(), new ScriptedStrategy(_ => new bool[3]));

        Assert.Throws<InvalidOperationException>(() => session.PlayDay());
    }

    //правил не шесть: сессия не создаётся
    [Fact]
    public void NotSixRules_Throws()
    {
        var rules = new ITeacherRule[] { ScriptedRule.Never() };

        Assert.Throws<ArgumentException>(() => new SimulationSession(rules, ScriptedStrategy.AlwaysAttend()));
    }
}