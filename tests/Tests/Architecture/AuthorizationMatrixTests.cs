using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using TavoSoft.App.Common.Security;
using TavoSoft.Tests.Infrastructure;
using Xunit;

namespace TavoSoft.Tests.Architecture;

public sealed class AuthorizationMatrixTests
{
    private static readonly HashSet<string> AuthenticatedAnyUserPaths = new(StringComparer.OrdinalIgnoreCase)
    {
        "/test/protected"
    };

    [Fact]
    public void EveryRouteEndpoint_MustHaveAuthorizePolicyOrJustifiedAllowAnonymous()
    {
        using AppTestFactory factory = new("Host=127.0.0.1;Port=1;Database=unused");
        _ = factory.Services;

        EndpointDataSource dataSource = factory.Services.GetRequiredService<EndpointDataSource>();
        List<RouteEndpoint> routeEndpoints = dataSource.Endpoints.OfType<RouteEndpoint>().ToList();

        Assert.NotEmpty(routeEndpoints);

        foreach (RouteEndpoint endpoint in routeEndpoints)
        {
            bool hasAllowAnonymous = endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null;
            bool hasJustification = endpoint.Metadata.GetMetadata<AllowAnonymousJustificationAttribute>() is not null;
            bool hasAuthorize = endpoint.Metadata.GetMetadata<IAuthorizeData>() is not null;

            if (hasAllowAnonymous)
            {
                Assert.True(
                    hasJustification,
                    $"Anonymous endpoint '{endpoint.DisplayName}' ({endpoint.RoutePattern.RawText}) MUST declare [AllowAnonymousJustification].");
            }
            else
            {
                Assert.False(hasJustification && !hasAllowAnonymous);

                string routePath = endpoint.RoutePattern.RawText ?? string.Empty;
                bool isStaticAssetsFallback =
                    string.Equals(routePath, "{**path:file}", StringComparison.Ordinal)
                    && string.Equals(endpoint.DisplayName, "Fallback {**path:file}", StringComparison.Ordinal);

                if (!AuthenticatedAnyUserPaths.Contains(routePath) && !isStaticAssetsFallback)
                {
                    Assert.True(
                        hasAuthorize,
                        $"Protected endpoint '{endpoint.DisplayName}' ({routePath}) must declare an explicit [Authorize] or RequirePermission policy unless listed in AuthenticatedAnyUserPaths.");
                }
            }
        }

        // Explicitly prove permission-gated test endpoint and MVC Controller routes carry expected policies.
        AssertHasPolicy(routeEndpoints, "/test/perm/staff-view", $"{PermissionPolicyNames.Prefix}staff.view");
        AssertHasPolicy(routeEndpoints, "/admin", IdentitySecurityExtensions.StaffOnlyPolicy);
        AssertHasPolicy(routeEndpoints, "/admin/staff", $"{PermissionPolicyNames.Prefix}staff.view");
        AssertHasPolicy(routeEndpoints, "/admin/staff/invite", $"{PermissionPolicyNames.Prefix}staff.create");
        AssertHasPolicy(routeEndpoints, "/admin/staff/resend-invite", $"{PermissionPolicyNames.Prefix}staff.create");
        AssertHasPolicy(routeEndpoints, "/admin/staff/{id:guid}/edit", $"{PermissionPolicyNames.Prefix}staff.edit");
        AssertHasPolicy(routeEndpoints, "/admin/staff/toggle-status", $"{PermissionPolicyNames.Prefix}staff.disable");
        AssertHasPolicy(routeEndpoints, "/admin/customers", $"{PermissionPolicyNames.Prefix}customers.view");
        AssertHasPolicy(routeEndpoints, "/admin/customers/{id:guid}", $"{PermissionPolicyNames.Prefix}customers.view");
        AssertHasPolicy(routeEndpoints, "/admin/customers/toggle-status", $"{PermissionPolicyNames.Prefix}customers.disable");
        AssertHasPolicy(routeEndpoints, "/admin/roles", $"{PermissionPolicyNames.Prefix}roles.view");
        AssertHasPolicy(routeEndpoints, "/admin/roles/{id:guid}", $"{PermissionPolicyNames.Prefix}roles.view");
        AssertHasPolicy(routeEndpoints, "/admin/roles/create", $"{PermissionPolicyNames.Prefix}roles.create");
        AssertHasPolicy(routeEndpoints, "/admin/roles/delete", $"{PermissionPolicyNames.Prefix}roles.delete");
        AssertHasPolicy(routeEndpoints, "/admin/audit", $"{PermissionPolicyNames.Prefix}audit.view");
        AssertHasPolicy(routeEndpoints, "/admin/logs", $"{PermissionPolicyNames.Prefix}logs.view");
        AssertHasPolicy(routeEndpoints, "/admin/api-logs", $"{PermissionPolicyNames.Prefix}logs.view");
        AssertHasPolicy(routeEndpoints, "/admin/api-logs/{id:guid}", $"{PermissionPolicyNames.Prefix}logs.view");
        AssertHasPolicy(routeEndpoints, "/admin/api-logs/test-sms", $"{PermissionPolicyNames.Prefix}settings.edit");
        AssertHasPolicy(routeEndpoints, "/admin/categories", $"{PermissionPolicyNames.Prefix}categories.view");
        AssertHasPolicy(routeEndpoints, "/admin/categories/create", $"{PermissionPolicyNames.Prefix}categories.create");
        AssertHasPolicy(routeEndpoints, "/admin/categories/{id:guid}/edit", $"{PermissionPolicyNames.Prefix}categories.edit");
        AssertHasPolicy(routeEndpoints, "/admin/categories/delete", $"{PermissionPolicyNames.Prefix}categories.delete");
        AssertHasPolicy(routeEndpoints, "/admin/settings/remove-logo", $"{PermissionPolicyNames.Prefix}settings.edit");
        AssertHasPolicy(routeEndpoints, "/admin/about", $"{PermissionPolicyNames.Prefix}about.view");
        AssertHasPolicy(routeEndpoints, "/admin/about/create", $"{PermissionPolicyNames.Prefix}about.create");
        AssertHasPolicy(routeEndpoints, "/admin/about/{id:guid}/edit", $"{PermissionPolicyNames.Prefix}about.edit");
        AssertHasPolicy(routeEndpoints, "/admin/about/delete", $"{PermissionPolicyNames.Prefix}about.delete");

        // Authenticated customer/account routes MUST carry [Authorize] across all HTTP methods.
        AssertRequiresAuthentication(routeEndpoints, "/account");
        AssertRequiresAuthentication(routeEndpoints, "/account/profile");
        AssertRequiresAuthentication(routeEndpoints, "/account/password");
        AssertRequiresAuthentication(routeEndpoints, "/logout");
    }

    private static void AssertHasPolicy(
        IReadOnlyCollection<RouteEndpoint> endpoints,
        string expectedRoute,
        string expectedPolicy)
    {
        List<RouteEndpoint> matches = endpoints.Where(e =>
        {
            string normalized = "/" + (e.RoutePattern.RawText ?? string.Empty).TrimStart('/');
            return string.Equals(normalized, expectedRoute, StringComparison.OrdinalIgnoreCase);
        }).ToList();

        Assert.NotEmpty(matches);
        Assert.All(matches, match =>
        {
            IAuthorizeData? authData = match.Metadata.GetMetadata<IAuthorizeData>();
            Assert.NotNull(authData);
            Assert.Equal(expectedPolicy, authData.Policy);
        });
    }

    private static void AssertRequiresAuthentication(
        IReadOnlyCollection<RouteEndpoint> endpoints,
        string expectedRoute)
    {
        List<RouteEndpoint> matches = endpoints.Where(e =>
        {
            string normalized = "/" + (e.RoutePattern.RawText ?? string.Empty).TrimStart('/');
            return string.Equals(normalized, expectedRoute, StringComparison.OrdinalIgnoreCase);
        }).ToList();

        Assert.NotEmpty(matches);
        Assert.All(matches, match =>
        {
            Assert.Null(match.Metadata.GetMetadata<IAllowAnonymous>());
            Assert.NotNull(match.Metadata.GetMetadata<IAuthorizeData>());
        });
    }
}
