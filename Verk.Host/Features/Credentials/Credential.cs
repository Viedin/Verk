using Microsoft.EntityFrameworkCore;

namespace Verk.Host.Features.Credentials;

[PrimaryKey(nameof(Name))]
public sealed class Credential
{
    public required string Name { get; init; }

    public required byte[] EncryptedValue { get; set; }

    public required DateTimeOffset UpdatedAt { get; set; }
}
