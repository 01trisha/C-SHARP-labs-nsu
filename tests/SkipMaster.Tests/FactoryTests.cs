using SkipMaster.Core;

namespace SkipMaster.Tests;

public class FactoryTests
{
    //вид 0 даёт RandomRule
    [Fact]
    public void Kind0_CreatesRandomRule()
    {
        var rule = TeacherRuleFactory.CreateRandom(new SequenceRandomSource(0, 2, 3));

        Assert.IsType<RandomRule>(rule);
    }

    //вид 1 даёт FollowRule с нужным предметом A
    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(5)]
    public void Kind1_CreatesFollowRuleWithA(int a)
    {
        var rule = TeacherRuleFactory.CreateRandom(new SequenceRandomSource(1, a, 0));

        var follow = Assert.IsType<FollowRule>(rule);
        Assert.Equal((Subject)a, follow.A);
    }

    //вид 2 даёт XorRuleесли сырое B >= A, оно сдвигается на 1, чтобы не совпасть с A
    [Theory]
    [InlineData(4, 1, 4, 1)] //b < a — остаётся как есть
    [InlineData(2, 2, 2, 3)] //b == a — сдвигается на один вперёд
    [InlineData(0, 4, 0, 5)] //b > a — тоже сдвигается
    public void Kind2_CreatesXorRuleWithDifferentAAndB(int rawA, int rawB, int expectedA, int expectedB)
    {
        var rule = TeacherRuleFactory.CreateRandom(new SequenceRandomSource(2, rawA, rawB));

        var xor = Assert.IsType<XorRule>(rule);
        Assert.Equal((Subject)expectedA, xor.A);
        Assert.Equal((Subject)expectedB, xor.B);
    }

    //перебор всех входных чисел: A и B никогда не совпадают
    [Fact]
    public void Kind2_NeverPicksSameAAndB()
    {
        for (int a = 0; a < Subjects.Count; a++)
        for (int b = 0; b < Subjects.Count - 1; b++)
        {
            var xor = (XorRule)TeacherRuleFactory.CreateRandom(new SequenceRandomSource(2, a, b));
            Assert.NotEqual(xor.A, xor.B);
        }
    }

    //все 6 преподов из 18 чисел: порядок по предметам, по 3 числа на каждого, верные виды и параметры
    [Fact]
    public void CreateForAllSubjects_MakesSixRulesInSubjectOrder()
    {
        var source = new SequenceRandomSource(
            0, 0, 0,   //матанализ: RandomRule
            1, 2, 0,   //линейная алгебра: Follow, A = дискретка
            2, 1, 1,   //дискретка: Xor, A = лин. алгебра, B = дискретка (сдвиг)
            1, 5, 0,   //программирование: Follow, A = английский
            2, 5, 4,   //физика: Xor, A = английский, B = физика
            0, 3, 3);  //английский: RandomRule

        var rules = TeacherRuleFactory.CreateForAllSubjects(source);

        Assert.Equal(6, rules.Length);
        Assert.Equal(18, source.Calls); //по три числа на препода
        Assert.IsType<RandomRule>(rules[0]);
        Assert.Equal(Subject.DiscreteMath, Assert.IsType<FollowRule>(rules[1]).A);
        Assert.Equal((Subject.LinearAlgebra, Subject.DiscreteMath), (((XorRule)rules[2]).A, ((XorRule)rules[2]).B));
        Assert.Equal(Subject.English, Assert.IsType<FollowRule>(rules[3]).A);
        Assert.Equal((Subject.English, Subject.Physics), (((XorRule)rules[4]).A, ((XorRule)rules[4]).B));
        Assert.IsType<RandomRule>(rules[5]);
    }

    //один и тот же seed даёт одни и те же правила (воспроизводимость прогона)
    [Fact]
    public void SameSeed_GivesSameRules()
    {
        var first = TeacherRuleFactory.CreateForAllSubjects(new SystemRandomSource(42));
        var second = TeacherRuleFactory.CreateForAllSubjects(new SystemRandomSource(42));

        Assert.Equal(first.Select(r => r.Description), second.Select(r => r.Description));
    }
}