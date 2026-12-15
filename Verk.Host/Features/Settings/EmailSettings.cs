using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace Verk.Host.Features.Settings;

[PrimaryKey(nameof(Id))]
public sealed class EmailSettings
{
    public const int OnlyId = 1;

    public const string PasswordName = "settings.email.password";

    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    public int Id { get; init; } = OnlyId;

    public required string Host { get; set; }

    public required int Port { get; set; }

    public string? Username { get; set; }

    public byte[]? EncryptedPassword { get; set; }

    public required string From { get; set; }

    public required DateTimeOffset UpdatedAt { get; set; }
}
