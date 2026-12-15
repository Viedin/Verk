using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace Verk.Host.Features.Tokens;

public sealed class TokenStore(IDbContextFactory<VerkDbContext> databases)
{
    private const string Prefix = "verk_";

    public IReadOnlyList<ApiToken> List()
    {
        using var database = databases.CreateDbContext();
        return database.ApiTokens.AsNoTracking().OrderByDescending(token => token.Id).ToList();
    }

    public string Create(string name)
    {
        var secret = Prefix + Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

        using var database = databases.CreateDbContext();
        database.ApiTokens.Add(new ApiToken
        {
            Id = Guid.CreateVersion7().ToString("N"),
            Name = name.Trim(),
            Hash = Hash(secret),
            CreatedAt = DateTimeOffset.UtcNow,
        });
        database.SaveChanges();

        return secret;
    }

    public bool Verify(string secret)
    {
        if (!secret.StartsWith(Prefix, StringComparison.Ordinal) && !secret.StartsWith("kvarn_", StringComparison.Ordinal))
        {
            return false;
        }

        var hash = Hash(secret);

        using var database = databases.CreateDbContext();
        return database.ApiTokens
            .Where(token => token.Hash == hash)
            .ExecuteUpdate(token => token.SetProperty(t => t.LastUsedAt, DateTimeOffset.UtcNow)) > 0;
    }

    public void Revoke(string id)
    {
        using var database = databases.CreateDbContext();
        database.ApiTokens.Where(token => token.Id == id).ExecuteDelete();
    }

    private static string Hash(string secret) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));
}
