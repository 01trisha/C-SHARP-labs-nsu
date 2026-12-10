using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using SkipMaster.Data;

namespace SkipMaster.HostApp;

public sealed class SemesterDbContextDesignFactory : IDesignTimeDbContextFactory<SemesterDbContext>
{
    public SemesterDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__SkipMaster")
            ?? DotEnv.Read("ConnectionStrings__SkipMaster", Directory.GetCurrentDirectory());
        var options = new DbContextOptionsBuilder<SemesterDbContext>()
            .UseNpgsql(connectionString)
            .Options;
        return new SemesterDbContext(options);
    }
}
