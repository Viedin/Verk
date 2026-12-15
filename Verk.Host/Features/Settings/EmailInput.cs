using System.ComponentModel.DataAnnotations;
using System.Net.Mail;

namespace Verk.Host.Features.Settings;

public sealed class EmailInput : IValidatableObject
{
    private const int ImplicitTlsPort = 465;

    [Required]
    public string Host { get; set; } = "";

    [Range(1, 65535)]
    public int Port { get; set; } = 587;

    public string? Username { get; set; }

    public string? Password { get; set; }

    [Required]
    public string From { get; set; } = "";

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Port == ImplicitTlsPort)
        {
            yield return new ValidationResult("Port 465 (implicit TLS) isn't supported. Use 587, which uses STARTTLS.", [nameof(Port)]);
        }

        if (!MailAddress.TryCreate(From, out _))
        {
            yield return new ValidationResult("Write the sender as an address, like verk@example.com or Verk <verk@example.com>.", [nameof(From)]);
        }
    }
}
