using System.ComponentModel.DataAnnotations;

namespace TavoSoft.App.Common.Options;

public sealed class DataProtectionOptions
{
    public const string SectionName = "DataProtection";

    [Required(AllowEmptyStrings = false)]
    [StringLength(100)]
    public string ApplicationName { get; init; } = "TavoSoft.Platform";

    [StringLength(260)]
    public string? KeysPath { get; init; }
}
