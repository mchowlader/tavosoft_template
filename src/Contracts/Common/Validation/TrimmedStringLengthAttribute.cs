using System.ComponentModel.DataAnnotations;

namespace TavoSoft.Contracts.Common.Validation;

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
public sealed class TrimmedStringLengthAttribute(int minimumLength, int maximumLength)
    : ValidationAttribute(() => $"The {{0}} field must be between {minimumLength} and {maximumLength} characters after trimming.")
{
    public int MinimumLength { get; } = minimumLength;

    public int MaximumLength { get; } = maximumLength;

    public override bool IsValid(object? value)
    {
        if (value is null)
        {
            return true;
        }

        if (value is not string text)
        {
            return false;
        }

        string trimmed = text.Trim();
        return trimmed.Length >= MinimumLength && trimmed.Length <= MaximumLength;
    }
}
