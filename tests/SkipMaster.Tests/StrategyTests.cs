using SkipMaster.Core;
using SkipMaster.Strategy;

namespace SkipMaster.Tests;

public class StrategyTests
{
    //история, где студент ходил на всё, а спрашивали по сценарию
    private static StudentHistory AttendedEverything(int days, Func<int, bool[]> asked)
    {
        var history = new StudentHistory();
        for (int day = 1; day <= days; day++)
            history.Record(day, Days.All(true), asked(day));
        return history;
    }

    //стратегия смотрит историю день за днём, поэтому прогоняем её с 1-го дня до нужного
    private static bool[] DecisionOnDay(int day, IReadOnlyStudentHistory history)
    {
        var strategy = new BayesianSkipStrategy();
        bool[] decision = [];
        for (int d = 1; d <= day; d++)
            decision = strategy.DecideDay(d, history);
        return decision;
    }

    [Fact]
    public void EmptyHistory_AttendsEverything()
    {
        var decision = new BayesianSkipStrategy().DecideDay(1, new StudentHistory());

        Assert.Equal(Days.All(true), decision);
    }

    [Fact]
    public void ShortQuietHistory_StillAttendsEverything()
    {
        //за два тихих дня монетку ещё не исключить, риск ~5%, это слишком много
        var history = AttendedEverything(2, _ => Days.All(false));

        Assert.Equal(Days.All(true), DecisionOnDay(3, history));
    }

    [Fact]
    public void StablyNotAsked_SkipsEverything()
    {
        var history = AttendedEverything(19, _ => Days.All(false));

        Assert.Equal(Days.All(false), DecisionOnDay(20, history));
    }
    
    [Fact]
    public void StablyAsked_AttendsEverything()
    {
        //спрашивают каждый день, хотя вчера никого — так ведёт себя только монетка, а у неё 50%
        var history = AttendedEverything(19, _ => Days.All(true));

        Assert.Equal(Days.All(true), DecisionOnDay(20, history));
    }

    [Fact]
    public void VeryLongHistory_CoinTeacherIsStillAttended()
    {
        //в хосте дни идут бесконечно; на 1074-м дне вес монетки так мал, что double округлял риск до 0
        var history = AttendedEverything(1073, _ => Days.All(true));

        Assert.Equal(Days.All(true), DecisionOnDay(1074, history));
    }

    [Theory]
    [InlineData(Subject.Calculus)]
    [InlineData(Subject.LinearAlgebra)]
    [InlineData(Subject.DiscreteMath)]
    [InlineData(Subject.Programming)]
    [InlineData(Subject.Physics)]
    [InlineData(Subject.English)]
    public void EachSubjectDecidedOnItsOwn_OnlyAskedSubjectIsAttended(Subject asked)
    {
        var history = AttendedEverything(19, _ => Days.Only(asked));

        Assert.Equal(Days.Only(asked), DecisionOnDay(20, history));
    }

    [Theory]
    [InlineData(Subject.Calculus, Subject.English)]
    [InlineData(Subject.LinearAlgebra, Subject.Physics)]
    [InlineData(Subject.DiscreteMath, Subject.Programming)]
    public void TwoSubjectsAsked_OnlyThoseAreAttended(Subject first, Subject second)
    {
        var history = AttendedEverything(19, _ => Days.Only(first, second));

        Assert.Equal(Days.Only(first, second), DecisionOnDay(20, history));
    }

    [Fact]
    public void MixedHistory_SkipsOnlyWhereRuleSurelyWontAsk()
    {
        //матан — монетка по заданной последовательности, остальные зависят от вчера
        int[] coin = [0, 1, 1, 0, 1, 0, 0, 0, 1, 1, 0, 1, 0, 1, 1, 1, 0, 0, 1, 0, 1, 1, 0, 1, 0, 0, 1, 0, 1, 1, 0];
        var rules = new ITeacherRule[]
        {
            new RandomRule(new SequenceRandomSource(coin)),
            new FollowRule(Subject.Calculus),
            new XorRule(Subject.Calculus, Subject.LinearAlgebra),
            new FollowRule(Subject.Physics),
            new XorRule(Subject.Calculus, Subject.English),
            new FollowRule(Subject.DiscreteMath)
        };
        var session = new SimulationSession(rules, ScriptedStrategy.AlwaysAttend());
        for (int d = 0; d < 30; d++)
            session.PlayDay();

        var decision = DecisionOnDay(31, session.History);

        Assert.True(decision[(int)Subject.Calculus]); //монетку не прогуливаем
        for (int i = 1; i < Subjects.Count; i++)
        {
            bool willAsk = rules[i].ShouldAsk(session.Yesterday);
            //где спросят — идём; где точно не спросят — прогуливаем
            Assert.Equal(willAsk, decision[i]);
        }
        //в этом сценарии есть и прогулы, и пары, куда надо идти, — иначе тест ничего бы не проверял
        Assert.Contains(false, decision);
        Assert.Contains(true, decision.Skip(1));
    }

    [Fact]
    public void SameHistory_GivesSameDecision()
    {
        var history = AttendedEverything(10, day => Days.Only((Subject)(day % Subjects.Count)));

        Assert.Equal(DecisionOnDay(11, history), DecisionOnDay(11, history));
    }

    [Fact]
    public void NewSemesterOnSameInstance_StartsFromScratch()
    {
        var strategy = new BayesianSkipStrategy();
        var quiet = AttendedEverything(19, _ => Days.All(false));
        for (int d = 1; d <= 20; d++)
            strategy.DecideDay(d, quiet);

        //день снова 1 — прошлый опыт должен забыться
        Assert.Equal(Days.All(true), strategy.DecideDay(1, new StudentHistory()));
    }

    [Fact]
    public void SkippedClass_CountsAsNotAsked()
    {
        //на физику не ходили, но раз не вылетели — там не спрашивали; это то же, что тихий семестр
        var history = new StudentHistory();
        for (int day = 1; day <= 19; day++)
            history.Record(day, Days.AllExcept(Subject.Physics), Days.All(false));

        Assert.Equal(Days.All(false), DecisionOnDay(20, history));
    }
}
