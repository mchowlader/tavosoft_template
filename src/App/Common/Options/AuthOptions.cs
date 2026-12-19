namespace TavoSoft.App.Common.Options;

/// <summary>
/// Controls authentication and onboarding toggles across client deployments.
/// Set <see cref="AllowPublicRegistration"/> to <c>false</c> for internal back-office apps.
/// </summary>
public sealed class AuthOptions
{
    public const string SectionName = "Auth";

    public bool AllowPublicRegistration { get; init; } = true;
}
