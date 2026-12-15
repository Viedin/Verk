using Verk.Client;
using Verk.Host.Features.Credentials;
using Microsoft.EntityFrameworkCore;

namespace Verk.Host.Features.Settings;

public sealed class EmailSettingsStore(IDbContextFactory<VerkDbContext> databases, CredentialStore secrets)
{
    public EmailSettings? Find()
    {
        using var database = databases.CreateDbContext();
        return database.EmailSettings.AsNoTracking().FirstOrDefault();
    }

    public bool IsSet()
    {
        using var database = databases.CreateDbContext();
        return database.EmailSettings.Any();
    }

    public void Save(EmailInput input)
    {
        using var database = databases.CreateDbContext();
        using var transaction = database.Database.BeginTransaction();
        var host = input.Host.Trim();
        var username = string.IsNullOrWhiteSpace(input.Username) ? null : input.Username.Trim();
        var existing = database.EmailSettings.Find(EmailSettings.OnlyId);

        if (existing?.EncryptedPassword is not null && username is not null && string.IsNullOrEmpty(input.Password) &&
            (!host.Equals(existing.Host, StringComparison.OrdinalIgnoreCase) || input.Port != existing.Port || username != existing.Username))
        {
            throw new ApiProblem(StatusCodes.Status400BadRequest,
                "Enter the password for the new server, port or username, or clear the username to disable sign-in.");
        }

        var password = username is null ? null
            : input.Password is { Length: > 0 } entered ? secrets.Encrypt(EmailSettings.PasswordName, entered)
            : existing?.EncryptedPassword;

        var settings = new EmailSettings
        {
            Host = host,
            Port = input.Port,
            Username = username,
            EncryptedPassword = password,
            From = input.From.Trim(),
            UpdatedAt = DateTimeOffset.UtcNow,
        };

        if (existing is null)
        {
            database.EmailSettings.Add(settings);
        }
        else
        {
            database.Entry(existing).CurrentValues.SetValues(settings);
        }

        database.SaveChanges();
        transaction.Commit();
    }

    public void Remove()
    {
        using var database = databases.CreateDbContext();
        database.EmailSettings.ExecuteDelete();
    }

    public SmtpServer? Resolve() =>
        Find() is { } settings
            ? new SmtpServer(
                settings.Host,
                settings.Port,
                settings.Username,
                settings.EncryptedPassword is { } password ? secrets.Decrypt(EmailSettings.PasswordName, password) : null,
                settings.From)
            : null;
}
