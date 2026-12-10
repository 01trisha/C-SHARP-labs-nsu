using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.EntityFrameworkCore;
using SkipMaster.Core;
using SkipMaster.Data;
using SkipMaster.HostApp;
using SkipMaster.HostApp.Services;
using SkipMaster.Strategy;

var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory
});

builder.Configuration.AddCommandLine(args, new Dictionary<string, string>
{
    ["--seed"] = $"{SimulationOptions.Section}:{nameof(SimulationOptions.Seed)}",
    ["--interval"] = $"{SimulationOptions.Section}:{nameof(SimulationOptions.DayIntervalSeconds)}",
    ["--mode"] = $"{SimulationOptions.Section}:{nameof(SimulationOptions.Mode)}"
});

string? mode = builder.Configuration[$"{SimulationOptions.Section}:{nameof(SimulationOptions.Mode)}"];
if (mode is not (null or "new" or "resume"))
{
    Console.Error.WriteLine("укажите --mode new или --mode resume");
    return 1;
}

if (mode is not null)
{
    string? connectionString = builder.Configuration.GetConnectionString("SkipMaster")
        ?? DotEnv.Read("ConnectionStrings__SkipMaster");
    if (string.IsNullOrWhiteSpace(connectionString))
    {
        Console.Error.WriteLine("задайте ConnectionStrings__SkipMaster в .env по примеру .env.example");
        return 1;
    }

    builder.Services.AddDbContextFactory<SemesterDbContext>(options => options.UseNpgsql(connectionString));
    builder.Services.AddSingleton<ISemesterStore, PostgresSemesterStore>();
}

builder.Services.Configure<SimulationOptions>(builder.Configuration.GetSection(SimulationOptions.Section));

builder.Services.AddSingleton(sp =>
    new SimulationSeed(sp.GetRequiredService<IOptions<SimulationOptions>>().Value.Seed ?? Random.Shared.Next()));
builder.Services.AddSingleton<IRandomSource>(sp =>
    new SystemRandomSource(sp.GetRequiredService<SimulationSeed>().Value));
builder.Services.AddSingleton<ITeacherBoard, TeacherBoard>();
builder.Services.AddSingleton<ISkipStrategy, BayesianSkipStrategy>();
builder.Services.AddSingleton<IProgressReporter, ConsoleProgressReporter>();

builder.Services.AddHostedService<SimulationWorker>();
builder.Services.AddHostedService<KeyPressStopper>();

await builder.Build().RunAsync();
return Environment.ExitCode;
