using SkipMaster.Core;

namespace SkipMaster.HostApp.Services;

internal sealed record SavedSemester(
    long Id, int Seed, IReadOnlyList<SavedRule> Rules, IReadOnlyList<DayOutcome> Days)
{
    public ITeacherRule[] RestoreRules()
    {
        var random = new SystemRandomSource(Seed);

        //сначала генератор тратится на выбор правил, потом на монетки каждого дня
        TeacherRuleFactory.CreateForAllSubjects(random);
        var rules = Rules.Select(rule => rule.Create(random)).ToArray();
        int coinsPerDay = rules.Count(rule => rule is RandomRule);
        for (int i = 0; i < Days.Count * coinsPerDay; i++)
            random.Next(2);

        return rules;
    }
}

internal sealed record SavedRule(string Kind, Subject? A = null, Subject? B = null)
{
    public static SavedRule From(ITeacherRule rule) => rule switch
    {
        RandomRule => new("random"),
        FollowRule follow => new("follow", follow.A),
        XorRule xor => new("xor", xor.A, xor.B),
        _ => throw new InvalidOperationException("неизвестное правило преподавателя")
    };

    public ITeacherRule Create(IRandomSource random) => this switch
    {
        { Kind: "random" } => new RandomRule(random),
        { Kind: "follow", A: Subject a } => new FollowRule(a),
        { Kind: "xor", A: Subject a, B: Subject b } => new XorRule(a, b),
        _ => throw new InvalidOperationException("неизвестное правило преподавателя в базе")
    };
}
