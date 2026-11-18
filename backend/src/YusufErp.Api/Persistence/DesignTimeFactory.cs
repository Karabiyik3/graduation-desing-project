using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace YusufErp.Api.Persistence;

public sealed class DesignTimeFactory : IDesignTimeDbContextFactory<ErpDbContext>
{
    // Model/migration generation never connects to a database or loads privileged local settings.
    public ErpDbContext CreateDbContext(string[] args) => new(new DbContextOptionsBuilder<ErpDbContext>()
        .UseNpgsql(options => options.MigrationsHistoryTable("__EFMigrationsHistory", "erp")).Options);
}
