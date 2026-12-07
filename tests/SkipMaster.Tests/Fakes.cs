using SkipMaster.Core;

namespace SkipMaster.Tests;

//отдаёт заранее заданные числа по очереди — рандом полностью под контролем теста
public sealed class SequenceRandomSource(params int[] values) : IRandomSource
{
    private int _next;

    public int Calls => _next;

    public int Next(int maxExclusive)
    {
        if (_next >= values.Length)
            throw new InvalidOperationException("последовательность кончилась");

        int value = values[_next++];
        if (value < 0 || value >= maxExclusive)
            throw new ArgumentOutOfRangeException(nameof(maxExclusive), $"{value} не влезает в [0, {maxExclusive})");

        return value;
    }
}

//препод по сценарию: ответы заданы заранее, последний повторяется; запоминает, какое «вчера» ему дали
public sealed class ScriptedRule(params bool[] answers) : ITeacherRule
{
    public List<bool[]> SeenYesterdays { get; } = [];

    public string Description => "по сценарию";

    public bool ShouldAsk(IReadOnlyList<bool> yesterday)
    {
        SeenYesterdays.Add(yesterday.ToArray());
        if (answers.Length == 0)
            return false;

        int i = Math.Min(SeenYesterdays.Count - 1, answers.Length - 1);
        return answers[i];
    }

    public static ScriptedRule Never() => new(false);
    public static ScriptedRule Always() => new(true);
}

//студент по сценарию: решение на каждый день задаёт функция
public sealed class ScriptedStrategy(Func<int, bool[]> decide) : ISkipStrategy
{
    public int Calls { get; private set; }

    public string Name => "по сценарию";

    public bool[] DecideDay(int day, IReadOnlyStudentHistory history)
    {
        Calls++;
        return decide(day);
    }

    public static ScriptedStrategy AlwaysAttend() => new(_ => Days.All(true));
}

public static class Days
{
    public static bool[] All(bool value) => Enumerable.Repeat(value, Subjects.Count).ToArray();

    //все true, кроме перечисленных предметов
    public static bool[] AllExcept(params Subject[] subjects)
    {
        var result = All(true);
        foreach (var s in subjects)
            result[(int)s] = false;
        return result;
    }

    //все false, кроме перечисленных предметов
    public static bool[] Only(params Subject[] subjects)
    {
        var result = All(false);
        foreach (var s in subjects)
            result[(int)s] = true;
        return result;
    }
}
