using SkipMaster.Core;

namespace SkipMaster.Data;

public sealed class SemesterRow
{
    public long Id { get; set; }
    public int Seed { get; set; }
    public List<TeacherRuleRow> Rules { get; } = [];
    public List<SimulationDayRow> Days { get; } = [];
}

public sealed class TeacherRuleRow
{
    public long SemesterId { get; set; }
    public Subject Subject { get; set; }
    public required string Kind { get; set; }
    public Subject? SubjectA { get; set; }
    public Subject? SubjectB { get; set; }
}

public sealed class SimulationDayRow
{
    public long SemesterId { get; set; }
    public int Day { get; set; }
    public required bool[] Attended { get; set; }
    public required bool[] Asked { get; set; }
    public int TotalPleasure { get; set; }
    public Subject? ExpelledOn { get; set; }
}
