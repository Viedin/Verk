using Microsoft.EntityFrameworkCore;
using Verk.Host.Features.Settings;
using Microsoft.Extensions.Options;

namespace Verk.Host.Features.Credentials;

public sealed class CredentialStore
{
    private readonly IDbContextFactory<VerkDbContext> databases;
    private readonly Lazy<SecretCipher> cipher;

    public CredentialStore(IDbContextFactory<VerkDbContext> databases, IOptions<VerkOptions> options)
    {
        this.databases = databases;
        cipher = new Lazy<SecretCipher>(() => OpenCipher(options.Value.MasterKeyPath));
    }

    public void EnsureMasterKey() => _ = cipher.Value;

    public byte[] Encrypt(string name, string value) => cipher.Value.Encrypt(name, value);

    public string Decrypt(string name, byte[] encryptedValue) => cipher.Value.Decrypt(name, encryptedValue);

    public IReadOnlyDictionary<string, DateTimeOffset> List()
    {
        using var database = databases.CreateDbContext();
        return database.Credentials.AsNoTracking().ToDictionary(credential => credential.Name, credential => credential.UpdatedAt);
    }

    public bool Has(string key)
    {
        using var database = databases.CreateDbContext();
        return database.Credentials.Any(credential => credential.Name == key);
    }

    public IReadOnlyList<string> Missing(IEnumerable<string> keys)
    {
        var stored = List();
        return keys.Where(key => !stored.ContainsKey(key)).ToList();
    }

    public void Set(string key, string value)
    {
        var encryptedValue = cipher.Value.Encrypt(KeyName.Require(key), value);
        var now = DateTimeOffset.UtcNow;

        using var database = databases.CreateDbContext();

        if (database.Credentials.Find(key) is { } existing)
        {
            existing.EncryptedValue = encryptedValue;
            existing.UpdatedAt = now;
        }
        else
        {
            database.Credentials.Add(new Credential { Name = key, EncryptedValue = encryptedValue, UpdatedAt = now });
        }

        database.SaveChanges();
    }

    public void Remove(string key)
    {
        using var database = databases.CreateDbContext();
        database.Credentials.Where(credential => credential.Name == key).ExecuteDelete();
    }

    public IReadOnlyDictionary<string, string> Resolve(IEnumerable<string> keys)
    {
        var wanted = keys.Distinct().ToList();

        using var database = databases.CreateDbContext();
        var stored = database.Credentials.AsNoTracking()
            .Where(credential => wanted.Contains(credential.Name))
            .ToDictionary(credential => credential.Name);

        return wanted.ToDictionary(
            key => key,
            key => stored.TryGetValue(key, out var credential)
                ? cipher.Value.Decrypt(credential)
                : throw new InvalidOperationException($"Credential '{key}' is not set."));
    }

    private SecretCipher OpenCipher(string masterKeyPath)
    {
        using var database = databases.CreateDbContext();
        var sample = database.Credentials.AsNoTracking().FirstOrDefault() is { } credential
            ? (credential.Name, credential.EncryptedValue)
            : database.EmailSettings.AsNoTracking().Where(email => email.EncryptedPassword != null).FirstOrDefault() is { EncryptedPassword: { } password }
                ? (EmailSettings.PasswordName, password)
                : default((string Name, byte[] EncryptedValue)?);

        var opened = SecretCipher.Open(masterKeyPath, createIfMissing: sample is null);

        if (sample is { } stored)
        {
            opened.Decrypt(stored.Name, stored.EncryptedValue);
        }

        return opened;
    }
}
