using SkipMaster.ConditionalStrategy;
using SkipMaster.Core;

namespace SkipMaster.Tests;

public class ConditionalStrategyTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void QuietSemester_StartsSkippingOnEighthDay_AndResets(int firstDay)
    {
        var strategy = new ConditionalSkipStrategy();
        var history = new StudentHistory();
        for (int t = 0; t < 100; t++)
        {
            int day = firstDay + t;
            bool[] attend = strategy.DecideDay(day, history);
            Assert.Equal(Days.All(t < 7), attend);
            history.Record(day, attend, Days.All(false));
        }
        Assert.Equal(Days.All(true), strategy.DecideDay(firstDay, new StudentHistory()));
    }

    [Fact]
    public void IdenticalFollowers_CancelInXor_EvenWhenTheirSourceIsActive()
    {
        int[] flips = [0, 0, 1, 0, 1, 1, 1, 0, 1, 0, 0, 1, 0];
        ITeacherRule[] rules = [
            new RandomRule(new SequenceRandomSource(Enumerable.Range(0, 100).Select(i => flips[i % flips.Length]).ToArray())),
            new FollowRule(Subject.Calculus),
            new FollowRule(Subject.Calculus),
            new XorRule(Subject.LinearAlgebra, Subject.DiscreteMath),
            new FollowRule(Subject.Programming),
            new FollowRule(Subject.English)
        ];
        var observer = new SimulationSession(rules, ScriptedStrategy.AlwaysAttend());
        var strategy = new ConditionalSkipStrategy();
        for (int day = 1; day <= 100; day++)
        {
            bool[] attend = strategy.DecideDay(day, observer.History);
            if (day > 30)
            {
                bool previous = observer.Yesterday[(int)Subject.Calculus];
                Assert.Equal(new[] { true, previous, previous, false, false, false }, attend);
            }
            observer.PlayDay();
        }
    }
}
