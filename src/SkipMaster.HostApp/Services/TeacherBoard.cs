using SkipMaster.Core;

namespace SkipMaster.HostApp.Services;

//шесть преподов с их скрытыми правилами на этот запуск
public interface ITeacherBoard
{
    IReadOnlyList<ITeacherRule> Rules { get; }
}

public sealed class TeacherBoard(IRandomSource random) : ITeacherBoard
{
    private IReadOnlyList<ITeacherRule>? _rules;

    public IReadOnlyList<ITeacherRule> Rules => _rules ??= TeacherRuleFactory.CreateForAllSubjects(random);
}
