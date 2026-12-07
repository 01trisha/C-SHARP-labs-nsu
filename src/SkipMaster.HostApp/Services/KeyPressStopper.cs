using Microsoft.Extensions.Hosting;

namespace SkipMaster.HostApp.Services;

//ждёт любую клавишу и останавливает приложение
public sealed class KeyPressStopper(IHostApplicationLifetime lifetime) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        //если ввод перенаправлен (запуск из скрипта), клавиш не будет, остаётся ctrl+c
        if (Console.IsInputRedirected)
            return;

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                if (Console.KeyAvailable)
                {
                    Console.ReadKey(intercept: true);
                    lifetime.StopApplication();
                    return;
                }

                await Task.Delay(100, stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }
}
