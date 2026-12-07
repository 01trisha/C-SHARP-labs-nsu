namespace SkipMaster.HostApp;

public sealed class SimulationOptions
{
    public const string Section = "Simulation";

    //null — взять случайный
    public int? Seed { get; set; }

    public double DayIntervalSeconds { get; set; } = 5;
    public string? Mode { get; set; }
}
