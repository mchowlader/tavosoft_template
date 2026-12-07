using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace TavoSoft.App.Common.Security;

public sealed class PermissionPolicyProvider(
    IOptions<AuthorizationOptions> options,
    PermissionRegistry registry) : IAuthorizationPolicyProvider
{
    private readonly DefaultAuthorizationPolicyProvider _fallback = new(options);

    public Task<AuthorizationPolicy> GetDefaultPolicyAsync() =>
        _fallback.GetDefaultPolicyAsync();

    public Task<AuthorizationPolicy?> GetFallbackPolicyAsync() =>
        _fallback.GetFallbackPolicyAsync();

    public Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        if (policyName.StartsWith(PermissionPolicyNames.Prefix, StringComparison.Ordinal))
        {
            string permissionCode = policyName[PermissionPolicyNames.Prefix.Length..];
            if (!registry.IsValid(permissionCode))
            {
                return Task.FromResult<AuthorizationPolicy?>(null);
            }

            AuthorizationPolicy policy = new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .AddRequirements(new PermissionRequirement(permissionCode))
                .Build();

            return Task.FromResult<AuthorizationPolicy?>(policy);
        }

        return _fallback.GetPolicyAsync(policyName);
    }
}
