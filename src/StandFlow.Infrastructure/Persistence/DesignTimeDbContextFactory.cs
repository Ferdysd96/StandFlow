using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace StandFlow.Infrastructure.Persistence;

internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<StandFlowDbContext>
{
    public StandFlowDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<StandFlowDbContext>().UseSqlite("Data Source=design-time.db").Options);
}
