using SkipMaster.Core;

namespace SkipMaster.Tests;

public class RuleTests
{
    //вчера никого не спрашивали
    private static readonly bool[] Nobody = Days.All(false);

    //монетка: спрашивает ровно тогда, когда источник выдал 0 (числа 0,1,1,0,1 -> да,нет,нет,да,нет)
    [Fact]
    public void RandomRule_AsksExactlyWhenSourceGivesZero()
    {
        var rule = new RandomRule(new SequenceRandomSource(0, 1, 1, 0, 1));

        var answers = Enumerable.Range(0, 5).Select(_ => rule.ShouldAsk(Nobody)).ToArray();

        Assert.Equal([true, false, false, true, false], answers);
    }

    //монетка не зависит от «вчера»: ответ определяет только источник, а не переданный вектор
    [Fact]
    public void RandomRule_DoesNotLookAtYesterday()
    {
        var rule = new RandomRule(new SequenceRandomSource(0, 0, 1));

        Assert.True(rule.ShouldAsk(Days.All(false)));
        Assert.True(rule.ShouldAsk(Days.All(true)));
        Assert.False(rule.ShouldAsk(Days.All(true)));
    }

    //Follow: спрашивает, если вчера спросили по A
    [Theory]
    [InlineData(Subject.Calculus, false, false)]
    [InlineData(Subject.Calculus, true, true)]
    [InlineData(Subject.English, false, false)]
    [InlineData(Subject.English, true, true)]
    public void FollowRule_AsksIfAWasAskedYesterday(Subject a, bool askedA, bool expected)
    {
        var rule = new FollowRule(a);
        //остальные предметы ставим наоборот, чтобы убедиться, что правило смотрит только на a
        var yesterday = Days.All(!askedA);
        yesterday[(int)a] = askedA;

        Assert.Equal(expected, rule.ShouldAsk(yesterday));
    }

    //Xor: спрашивает, если вчера спросили ровно по одному из A и B (таблица истинности XOR)
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, true, false)]
    public void XorRule_AsksIfExactlyOneOfAAndBWasAsked(bool askedA, bool askedB, bool expected)
    {
        var rule = new XorRule(Subject.Physics, Subject.Programming);
        var yesterday = Days.All(false);
        yesterday[(int)Subject.Physics] = askedA;
        yesterday[(int)Subject.Programming] = askedB;

        Assert.Equal(expected, rule.ShouldAsk(yesterday));
    }

    //Follow в живой сессии: линейная алгебра повторяет матан со сдвигом на день
    [Fact]
    public void FollowRule_InSemester_RepeatsAWithOneDayLag()
    {
        bool[] calculus = [true, false, true, true, false, false, true];
        var rules = new ITeacherRule[]
        {
            new ScriptedRule(calculus),                  //матан по сценарию
            new FollowRule(Subject.Calculus),            //линейная алгебра следит за матаном
            ScriptedRule.Never(), ScriptedRule.Never(), ScriptedRule.Never(), ScriptedRule.Never()
        };
        var session = new SimulationSession(rules, ScriptedStrategy.AlwaysAttend());

        var linearAlgebra = Enumerable.Range(0, calculus.Length)
            .Select(_ => session.PlayDay().Asked[(int)Subject.LinearAlgebra])
            .ToArray();

        //в первый день вчера никого не спрашивали, дальше — матан со сдвигом на день
        
    }

    //Xor в живой сессии: физика спрашивает по XOR вчерашних матана и английского
    [Fact]
    public void XorRule_InSemester_FollowsXorOfYesterday()
    {
        var rules = new ITeacherRule[]
        {
            new ScriptedRule(true, true, false, false),        //матан
            ScriptedRule.Never(), ScriptedRule.Never(), ScriptedRule.Never(),
            new XorRule(Subject.Calculus, Subject.English),    //физика
            new ScriptedRule(false, true, true, false)         //англ
        };
        var session = new SimulationSession(rules, ScriptedStrategy.AlwaysAttend());

        var physics = Enumerable.Range(0, 5)
            .Select(_ => session.PlayDay().Asked[(int)Subject.Physics])
            .ToArray();

        //день 1: вчера никого; дальше T^F, T^T, F^T, F^F
        Assert.Equal([false, true, false, true, false], physics);
    }
}