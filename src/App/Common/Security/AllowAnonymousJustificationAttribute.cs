namespace TavoSoft.App.Common.Security;

/// <summary>
/// Mandatory justification metadata required alongside every [AllowAnonymous] / .AllowAnonymous() endpoint or page.
/// Enforced by the Authorization Matrix test.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public sealed class AllowAnonymousJustificationAttribute(string reason) : Attribute
{
    public string Reason { get; } = string.IsNullOrWhiteSpace(reason)
        ? throw new ArgumentException("An explicit justification reason is required for anonymous access.", nameof(reason))
        : reason;
}
