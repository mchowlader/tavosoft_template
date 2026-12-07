using System.ComponentModel.DataAnnotations;

namespace TavoSoft.Contracts.Common.Validation;

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
public sealed class NonEmptyGuidAttribute()
    : ValidationAttribute("The {0} field must be a non-empty GUID.")
{
    public override bool IsValid(object? value) => value switch
    {
        null => true,
        Guid guid => guid != Guid.Empty,
        _ => false,
    };
}
