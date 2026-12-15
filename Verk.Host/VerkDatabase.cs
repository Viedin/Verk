using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Verk.Host;

public static class VerkDatabase
{
    private const string FileName = "kvarn.db";

    public static IServiceCollection AddVerkDatabase(this IServiceCollection services) =>
        services.AddDbContextFactory<VerkDbContext>((provider, database) =>
        {
            var dataPath = provider.GetRequiredService<IOptions<VerkOptions>>().Value.DataPath;
            Directory.CreateDirectory(dataPath);
            database.UseSqlite(new SqliteConnectionStringBuilder { DataSource = Path.Combine(dataPath, FileName) }.ToString());
        });

    public static async Task MigrateVerkDatabaseAsync(this WebApplication app)
    {
        var databases = app.Services.GetRequiredService<IDbContextFactory<VerkDbContext>>();
        await using var database = await databases.CreateDbContextAsync();
        await database.Database.MigrateAsync();
    }
}
