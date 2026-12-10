namespace SkipMaster.Strategy;

public sealed class GraphBellmanSkipStrategy : ISkipStrategy
{
    private const int SubjectCount = 6;
    private const int SemesterDays = 100;
    private const double RandomRulePrior = 1.0 / 3.0;

    //b < 0 означает follow, иначе xor
    private readonly record struct Hypothesis(int A, int B, double Prior)
    {
        public bool Predict(bool[] yesterday) => B < 0 ? yesterday[A] : yesterday[A] != yesterday[B];
    }

    private static readonly Hypothesis[] Hypotheses = BuildHypotheses();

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
                //раз дошли до следующего дня, на прогуле не спросили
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
        int daysLeftAfterToday = Math.Max(0, SemesterDays - _daysObserved - 1);
        double randomWeight = RandomRulePrior * Math.Pow(0.5, _daysObserved);

        var askProbToday = new double[SubjectCount];
        var randPosterior = new double[SubjectCount];
        var detTodayZeroWeight = new double[SubjectCount];
        var detTotalWeight = new double[SubjectCount];

        for (int i = 0; i < SubjectCount; i++)
        {
            double detTotal = 0.0;
            double detAsked = 0.0;
            bool[] alive = _alive[i];

            for (int h = 0; h < Hypotheses.Length; h++)
            {
                if (!alive[h]) continue;
                double prior = Hypotheses[h].Prior;
                detTotal += prior;
                if (Hypotheses[h].Predict(_yesterday))
                    detAsked += prior;
            }

            detTotalWeight[i] = detTotal;
            detTodayZeroWeight[i] = detTotal - detAsked;

            double totalWeight = randomWeight + detTotal;
            if (detTotal == 0.0)
            {
                askProbToday[i] = 0.5;
                randPosterior[i] = 1.0;
            }
            else
            {
                askProbToday[i] = (randomWeight * 0.5 + detAsked) / totalWeight;
                randPosterior[i] = randomWeight / totalWeight;
            }
        }

        //примерно считаем, до каких предметов может дойти вопрос
        var eventuallyActiveProb = new double[SubjectCount];
        for (int i = 0; i < SubjectCount; i++)
        {
            eventuallyActiveProb[i] = _everAsked[i] ? 1.0 : randPosterior[i];
        }

        for (int iter = 0; iter < SubjectCount - 1; iter++)
        {
            for (int i = 0; i < SubjectCount; i++)
            {
                if (_everAsked[i] || detTotalWeight[i] == 0.0)
                    continue;

                double activeDetWeight = 0.0;
                bool[] alive = _alive[i];

                for (int h = 0; h < Hypotheses.Length; h++)
                {
                    if (!alive[h]) continue;
                    ref readonly Hypothesis hyp = ref Hypotheses[h];

                    double inputActiveProb = hyp.B < 0
                        ? eventuallyActiveProb[hyp.A]
                        : 1.0 - (1.0 - eventuallyActiveProb[hyp.A]) * (1.0 - eventuallyActiveProb[hyp.B]);

                    activeDetWeight += hyp.Prior * inputActiveProb;
                }

                double detCondActiveProb = activeDetWeight / detTotalWeight[i];
                eventuallyActiveProb[i] = randPosterior[i] + (1.0 - randPosterior[i]) * detCondActiveProb;
            }
        }

        //оцениваем, сколько прогулов смогут дать остальные дни
        double expectedFutureSkips = 0.0;
        for (int i = 0; i < SubjectCount; i++)
        {
            double detProb = 1.0 - randPosterior[i];
            if (detProb <= 0.0)
                continue;

            double probZeroForeverGivenDet = _everAsked[i]
                ? 0.0
                : Math.Clamp((1.0 - eventuallyActiveProb[i]) / detProb, 0.0, 1.0);

            double dailyRateGivenDet = probZeroForeverGivenDet * 1.0 + (1.0 - probZeroForeverGivenDet) * 0.5;
            expectedFutureSkips += detProb * dailyRateGivenDet * daysLeftAfterToday;
        }

        double totalFutureStake = _pleasure + 1.0 + daysLeftAfterToday * 1.0 + expectedFutureSkips;

        var effectiveRisk = new double[SubjectCount];
        for (int i = 0; i < SubjectCount; i++)
        {
            double p = askProbToday[i];

            bool isSilentCandidate = !_everAsked[i] && detTodayZeroWeight[i] == detTotalWeight[i] && daysLeftAfterToday > 0;

            if (isSilentCandidate)
            {
                //пока препод молчит, немного повышаем риск прогула
                double lookaheadPenalty = 1.0 + Math.Min(0.22, daysLeftAfterToday / (totalFutureStake + 1.0));
                effectiveRisk[i] = Math.Min(1.0, p * lookaheadPenalty);
            }
            else
            {
                effectiveRisk[i] = p;
            }
        }

        int[] order = Enumerable.Range(0, SubjectCount).OrderBy(i => effectiveRisk[i]).ToArray();

        int bestSkips = 0;
        double bestExpectedValue = totalFutureStake;
        double survivalProb = 1.0;

        for (int k = 1; k <= SubjectCount; k++)
        {
            int subjectIndex = order[k - 1];
            survivalProb *= (1.0 - effectiveRisk[subjectIndex]);

            double candidateValue = survivalProb * (totalFutureStake + k);
            if (candidateValue > bestExpectedValue)
            {
                bestExpectedValue = candidateValue;
                bestSkips = k;
            }
        }

        var attend = new bool[SubjectCount];
        Array.Fill(attend, true);
        for (int k = 0; k < bestSkips; k++)
            attend[order[k]] = false;

        return attend;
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
