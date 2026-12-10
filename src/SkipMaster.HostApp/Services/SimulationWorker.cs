using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SkipMaster.Core;

namespace SkipMaster.HostApp.Services;

internal sealed class SimulationWorker(
    ISkipStrategy strategy,
    ITeacherBoard board,
    SimulationSeed seed,
    IProgressReporter reporter,
    IOptions<SimulationOptions> options,
    IHostApplicationLifetime lifetime,
    ISemesterStore? store = null) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        SimulationSession? session = null;
        try
        {
            int semesterSeed = seed.Value;
            long semesterId = 0;
            IReadOnlyList<ITeacherRule> rules;
            if (store is not null)
                await store.InitializeAsync(stoppingToken);

            if (store is not null && options.Value.Mode == "resume")
            {
                var saved = await store.LoadUnfinishedAsync(stoppingToken);
                if (saved is null)
                {
                    Console.Error.WriteLine("нет незавершённых семестров, запустите с --mode new");
                    Environment.ExitCode = 1;
                    return;
                }

                semesterSeed = saved.Seed;
                semesterId = saved.Id;
                rules = saved.RestoreRules();
                session = SimulationSession.Restore(rules, strategy, saved.Days);
                Console.WriteLine($"семестр {semesterId} продолжен с дня {session.Day + 1}");
            }
            else
            {
                rules = board.Rules;
                session = new SimulationSession(rules, strategy);
                if (store is not null)
                {
                    semesterId = await store.CreateAsync(semesterSeed, rules, stoppingToken);
                    Console.WriteLine($"начат семестр {semesterId}");
                }
            }

            reporter.ReportStart(semesterSeed, strategy, rules);
            var interval = TimeSpan.FromSeconds(options.Value.DayIntervalSeconds);
            while (!stoppingToken.IsCancellationRequested)
            {
                DayOutcome day = session.PlayDay();

                //если остановили во время дня, даём записи закончиться
                if (store is not null)
                    await store.SaveDayAsync(semesterId, day);

                reporter.ReportDay(day, session);

                if (session.Expelled)
                {
                    reporter.ReportExpelled(session);
                    return;
                }

                if (store is not null && session.Day == SemesterSimulator.DefaultDays)
                {
                    reporter.ReportCompleted(session);
                    return;
                }

                await Task.Delay(interval, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (exception is NpgsqlException or DbUpdateException)
        {
            Console.Error.WriteLine($"ошибка postgresql — {exception.Message}");
            Environment.ExitCode = 1;
            return;
        }
        finally
        {
            lifetime.StopApplication();
        }

        if (session is not null)
            reporter.ReportStopped(session);
    }
}
