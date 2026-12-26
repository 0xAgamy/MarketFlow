using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace MarketFlow.Infrastructure.Data;

// Lets `dotnet ef migrations add ... --project MarketFlow.Infrastructure` run without
// booting the Api host (which needs Env/config.json and a live database).
public class StoreContextDesignTimeFactory : IDesignTimeDbContextFactory<StoreContext>
{
    public StoreContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<StoreContext>();
        optionsBuilder.UseSqlServer(
            "Server=localhost,1433;Database=MarketFlow;User Id=sa;Password=DesignTimeOnly!123;TrustServerCertificate=True");

        return new StoreContext(optionsBuilder.Options);
    }
}
