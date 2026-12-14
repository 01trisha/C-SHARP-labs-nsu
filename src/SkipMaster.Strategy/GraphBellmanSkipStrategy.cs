namespace SkipMaster.Strategy;

public sealed class GraphBellmanSkipStrategy : ISkipStrategy
{
    private const double RiskTolerance = 500.0;
    private const double MaxPenalty = 0.22;
    private const int SubjectCount = 6;
    private const int SemesterDays = 100;
    private const double RandomRulePrior = 1.0 / 3.0;

    //b < 0 для повтора, иначе xor
    private readonly record struct Hypothesis(int A, int B, double Prior)
    {
        public bool Predict(bool[] yesterday) => B < 0 ? yesterday[A] : yesterday[A] != yesterday[B];
    }

    private static readonly Hypothesis[] Hypotheses = BuildHypotheses();
    private static readonly double UnitGain = Math.Exp(1.0 / RiskTolerance) - 1.0;

    private readonly bool[][] _alive = new bool[SubjectCount][];
    private bool[] _yesterday = new bool[SubjectCount];
    private bool[] _everAsked = new bool[SubjectCount];
    private int? _lastDay;
    private int _daysObserved;
    private int _pleasure;

    public GraphBellmanSkipStrategy() => Reset();

    public string Name => "Graph-Bellman Skipper";

    public bool[] DecideDay(int day, IReadOnlyStudentHistory history)
    {
        if (_lastDay is not int lastDay || day <= lastDay)
            Reset();
        else
            Observe(lastDay, history);

        _lastDay = day;
        return ChooseAttendance();
    }

    private void Reset()
    {
        for (int i = 0; i < SubjectCount; i++)
        {
            _alive[i] = new bool[Hypotheses.Length];
            Array.Fill(_alive[i], true);
        }

        _yesterday = new bool[SubjectCount];
        _everAsked = new bool[SubjectCount];
        _lastDay = null;
        _daysObserved = 0;
        _pleasure = 0;
    }

    private void Observe(int day, IReadOnlyStudentHistory history)
    {
        var asked = new bool[SubjectCount];
        int skipped = 0;

        for (int i = 0; i < SubjectCount; i++)
        {
            if (history.Attended(day, (Subject)i))
            {
                asked[i] = history.WasAsked(day, (Subject)i) == true;
            }
            else
            {
                //раз не вылетел, значит не спросили
                asked[i] = false;
                skipped++;
            }

            if (asked[i])
                _everAsked[i] = true;
        }

        for (int teacher = 0; teacher < SubjectCount; teacher++)
        {
            bool[] aliveForTeacher = _alive[teacher];
            for (int h = 0; h < Hypotheses.Length; h++)
            {
                if (aliveForTeacher[h] && Hypotheses[h].Predict(_yesterday) != asked[teacher])
                    aliveForTeacher[h] = false;
            }
        }

        _daysObserved++;
        _pleasure += 1 + skipped;
        _yesterday = asked;
    }

    private bool[] ChooseAttendance()
    {
        int daysLeft = SemesterDays - _daysObserved - 1;
        double randomWeight = RandomRulePrior * Math.Pow(0.5, _daysObserved);
        Span<double> risk = stackalloc double[SubjectCount];
        Span<double> coin = stackalloc double[SubjectCount];
        Span<double> detWeight = stackalloc double[SubjectCount];
        Span<int> order = stackalloc int[SubjectCount];
        var attend = new bool[SubjectCount];
        int candidates = 0;
        int skips = 0;

        for (int i = 0; i < SubjectCount; i++)
        {
            double total = 0.0;
            double asked = 0.0;
            for (int h = 0; h < Hypotheses.Length; h++)
            {
                if (!_alive[i][h]) continue;
                ref readonly Hypothesis hyp = ref Hypotheses[h];
                total += hyp.Prior;
                if (hyp.Predict(_yesterday))
                    asked += hyp.Prior;
            }

            detWeight[i] = total;
            coin[i] = randomWeight / (total + randomWeight);
            risk[i] = (asked + 0.5 * randomWeight) / (total + randomWeight);

            if (risk[i] < 1.0 / (SemesterDays * (SubjectCount + 1) * (1 + MaxPenalty)))
                skips++;
            else if (risk[i] >= 1.0 / SemesterDays)
                attend[i] = true;
            else
                order[candidates++] = i;
        }

        if (candidates == 0)
            return attend;

        double stake = _pleasure + 1 + daysLeft * DailyPleasure(coin, detWeight);
        double penalty = 1.0 + Math.Min(MaxPenalty, daysLeft / (stake + 1));
        Span<double> adjusted = stackalloc double[SubjectCount];
        for (int k = 0; k < candidates; k++)
        {
            int i = order[k];
            adjusted[k] = _everAsked[i] ? risk[i] : risk[i] * penalty;
        }

        //начинаю с самых безопасных пар
        adjusted[..candidates].Sort(order[..candidates]);
        int first = 0;
        while (first < candidates && adjusted[first] * (stake + skips + 1) < 1.0)
        {
            first++;
            skips++;
        }

        //проверяю, стоит ли прогулять ещё
        for (int k = first; k < candidates; k++)
        {
            int i = order[k];
            //если тут спросят, это монетка
            double loss = _pleasure + 1 + skips + daysLeft * DailyPleasure(coin, detWeight, i);
            double cost = Math.Exp((loss + 1) / RiskTolerance) - 1.0;
            attend[i] = risk[i] * cost >= UnitGain;
            if (!attend[i])
                skips++;
        }
        return attend;
    }

    private double DailyPleasure(ReadOnlySpan<double> coin, ReadOnlySpan<double> detWeight, int source = -1)
    {
        Span<double> active = stackalloc double[SubjectCount];
        for (int i = 0; i < SubjectCount; i++)
            active[i] = i == source || _everAsked[i] ? 1.0 : coin[i];

        //за шаг прохожу одну связь
        Span<double> snapshot = stackalloc double[SubjectCount];
        for (int step = 0; step < SubjectCount - 1; step++)
        {
            if (source >= 0)
                active.CopyTo(snapshot);
            ReadOnlySpan<double> inputs = source >= 0 ? snapshot : active;

            for (int i = 0; i < SubjectCount; i++)
            {
                if (i == source || _everAsked[i] || detWeight[i] == 0.0)
                    continue;

                double weight = 0.0;
                for (int h = 0; h < Hypotheses.Length; h++)
                {
                    if (!_alive[i][h]) continue;
                    ref readonly Hypothesis hyp = ref Hypotheses[h];
                    //повтор себя не даст первый вопрос
                    double a = source >= 0 && hyp.A == i ? 0.0 : inputs[hyp.A];
                    double b = hyp.B < 0 || (source >= 0 && hyp.B == i) ? 0.0 : inputs[hyp.B];
                    weight += hyp.Prior * (a + b - a * b);
                }
                active[i] = coin[i] + (1.0 - coin[i]) * weight / detWeight[i];
            }
        }

        double daily = 1.0;
        for (int i = 0; i < SubjectCount; i++)
            if (i != source)
                daily += 1.0 - 0.5 * (active[i] + coin[i]);
        return daily;
    }

    private static Hypothesis[] BuildHypotheses()
    {
        var result = new List<Hypothesis>(21);
        for (int a = 0; a < SubjectCount; a++)
            result.Add(new Hypothesis(a, -1, 1.0 / 3.0 / SubjectCount));

        int pairs = SubjectCount * (SubjectCount - 1) / 2;
        for (int a = 0; a < SubjectCount; a++)
            for (int b = a + 1; b < SubjectCount; b++)
                result.Add(new Hypothesis(a, b, 1.0 / 3.0 / pairs));

        return result.ToArray();
    }
}
