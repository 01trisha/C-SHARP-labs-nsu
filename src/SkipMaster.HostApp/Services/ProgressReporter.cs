using SkipMaster.Core;

namespace SkipMaster.HostApp.Services;

//всё, что печатается в консоль, собрано тут
public interface IProgressReporter
{
    void ReportStart(int seed, ISkipStrategy strategy, IReadOnlyList<ITeacherRule> rules);
    void ReportDay(DayOutcome day, SimulationSession session);
    void ReportExpelled(SimulationSession session);
    void ReportCompleted(SimulationSession session);
    void ReportStopped(SimulationSession session);
}

public sealed class ConsoleProgressReporter : IProgressReporter
{
    public void ReportStart(int seed, ISkipStrategy strategy, IReadOnlyList<ITeacherRule> rules)
    {
        Console.WriteLine($"seed: {seed}");
        Console.WriteLine($"стратегия: {strategy.Name}");
        Console.WriteLine("правила преподавателей (студент их не знает):");
        foreach (var subject in Subjects.All)
            Console.WriteLine($"  {subject.DisplayName(),-22} {rules[(int)subject].Description}");
        Console.WriteLine("любая клавиша или ctrl+c — остановить");
        Console.WriteLine();
    }

    public void ReportDay(DayOutcome day, SimulationSession session)
    {
        //. был   ? был и спросили   - прогулял   ! прогулял и спросили
        var marks = new char[Subjects.Count];
        for (int i = 0; i < marks.Length; i++)
            marks[i] = (day.Attended[i], day.Asked[i]) switch
            {
                (true, false) => '.',
                (true, true) => '?',
                (false, false) => '-',
                (false, true) => '!'
            };

        Console.WriteLine($"день {day.Day,4}: [{new string(marks)}]  всего {session.TotalPleasure,5}  в среднем {session.AveragePerDay:F2}/день");
    }

    public void ReportExpelled(SimulationSession session)
    {
        Console.WriteLine();
        Console.WriteLine($"ВЫЛЕТ на дне {session.ExpelledOnDay}: спросили по «{session.ExpelledOn!.Value.DisplayName()}» на прогуле, всё сгорело");
        ReportSummary(session);
    }

    public void ReportStopped(SimulationSession session)
    {
        Console.WriteLine();
        Console.WriteLine("остановлено");
        ReportSummary(session);
    }

    public void ReportCompleted(SimulationSession session)
    {
        Console.WriteLine();
        Console.WriteLine("семестр закончен");
        ReportSummary(session);
    }

    private static void ReportSummary(SimulationSession session)
    {
        Console.WriteLine($"дней: {session.Day}, прогуляно пар: {session.SkippedClasses}");
        Console.WriteLine($"общее удовольствие: {session.TotalPleasure}");
        Console.WriteLine($"среднее удовольствие/день: {session.AveragePerDay:F2}");
    }
}
