namespace SkipMaster.HostApp.Services;

//seed выбирается один раз на запуск, чтобы его можно было напечатать и повторить прогон
public sealed record SimulationSeed(int Value);
