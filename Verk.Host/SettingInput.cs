using System.ComponentModel.DataAnnotations;

namespace Verk.Host;

public sealed class SettingInput
{
    [Required]
    [RegularExpression(KeyName.Pattern, ErrorMessage = KeyName.Rule)]
    public string Name { get; set; } = "";

    [Required]
    public string Value { get; set; } = "";
}
