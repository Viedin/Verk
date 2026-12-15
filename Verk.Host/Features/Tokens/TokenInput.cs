using System.ComponentModel.DataAnnotations;

namespace Verk.Host.Features.Tokens;

public sealed class TokenInput
{
    [Required]
    [StringLength(100)]
    public string Name { get; set; } = "";
}
