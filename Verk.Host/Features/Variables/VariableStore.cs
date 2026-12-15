using Microsoft.EntityFrameworkCore;

namespace Verk.Host.Features.Variables;

public sealed class VariableStore(IDbContextFactory<VerkDbContext> databases)
{
    public IReadOnlyDictionary<string, string> List()
    {
        using var database = databases.CreateDbContext();
        return database.Variables.AsNoTracking().ToDictionary(variable => variable.Name, variable => variable.Value);
    }

    public string? Find(string key)
    {
        using var database = databases.CreateDbContext();
        return database.Variables.AsNoTracking()
            .Where(variable => variable.Name == key)
            .Select(variable => variable.Value)
            .FirstOrDefault();
    }

    public IReadOnlyList<string> Missing(IEnumerable<string> keys)
    {
        var stored = List();
        return keys.Where(key => !stored.ContainsKey(key)).ToList();
    }

    public IReadOnlyDictionary<string, string> Resolve(IEnumerable<string> keys)
    {
        var stored = List();
        return keys.Distinct().ToDictionary(
            key => key,
            key => stored.TryGetValue(key, out var value)
                ? value
                : throw new InvalidOperationException($"Variable '{key}' is not set."));
    }

    public void Set(string key, string value)
    {
        var now = DateTimeOffset.UtcNow;

        using var database = databases.CreateDbContext();

        if (database.Variables.Find(KeyName.Require(key)) is { } existing)
        {
            existing.Value = value;
            existing.UpdatedAt = now;
        }
        else
        {
            database.Variables.Add(new Variable { Name = key, Value = value, UpdatedAt = now });
        }

        database.SaveChanges();
    }

    public void Remove(string key)
    {
        using var database = databases.CreateDbContext();
        database.Variables.Where(variable => variable.Name == key).ExecuteDelete();
    }
}
