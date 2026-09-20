using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using PropertyIntelligence.Infrastructure.Persistence;

namespace PropertyIntelligence.Infrastructure;

public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<PropertyIntelligenceDbContext>
{
    public PropertyIntelligenceDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<PropertyIntelligenceDbContext>()
            .UseNpgsql("Host=localhost;Database=propertyintelligence;Username=pi;Password=pi", o => o.UseNetTopologySuite())
            .Options;
        return new PropertyIntelligenceDbContext(options);
    }
}
