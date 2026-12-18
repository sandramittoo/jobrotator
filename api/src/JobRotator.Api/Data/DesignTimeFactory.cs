using Microsoft.EntityFrameworkCore.Design;

namespace JobRotator.Api.Data;

/// <summary>Lets <c>dotnet ef</c> build the model without starting the web host. Generating a migration never connects.</summary>
public sealed class DesignTimeFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var url = Environment.GetEnvironmentVariable("DATABASE_URL") ?? "postgres://design:design@localhost:5432/design";
        return new AppDbContext(DbSetup.Options(DbSetup.CreateDataSource(url)).Options);
    }
}
