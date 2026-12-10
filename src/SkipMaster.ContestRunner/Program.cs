using System.Diagnostics;
using SkipMaster.Core;
using SkipMaster.Strategy;

Console.WriteLine("начальный сид (0)");
var seedInput = Console.ReadLine();
int seed = 0;
if (!string.IsNullOrWhiteSpace(seedInput) && !int.TryParse(seedInput, out seed))
{
    Console.Error.WriteLine("сид должен быть целым числом");
    return 1;
}

Console.WriteLine("сколько семестров (1000)");
var countInput = Console.ReadLine();
int count = 1000;
if (!string.IsNullOrWhiteSpace(countInput) && (!int.TryParse(countInput, out count) || count < 1))
{
    Console.Error.WriteLine("число семестров должно быть больше нуля");
    return 1;
}

ISkipStrategy strategy = new GraphBellmanSkipStrategy();
long totalPleasure = 0;
int expulsions = 0;
var timer = Stopwatch.StartNew();

for (int i = 0; i < count; i++)
{
    int semesterSeed = unchecked(seed + i);
    var rules = TeacherRuleFactory.CreateForAllSubjects(new Random(semesterSeed));
    var result = new SemesterSimulator(rules).Run(strategy);
    totalPleasure += result.TotalPleasure;
    if (result.Expelled)
        expulsions++;
}

timer.Stop();
Console.WriteLine($"семестров {count}");
Console.WriteLine($"среднее удовольствие {(double)totalPleasure / count:F2}");
Console.WriteLine($"вылетов {expulsions}");
Console.WriteLine($"время {timer.Elapsed.TotalSeconds:F2} с");
return 0;
