using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using TavoSoft.App.Common.Security;

namespace TavoSoft.App.Common.Health;

public static class HealthEndpoints
{
    public static IEndpointRouteBuilder MapAppHealthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        // Liveness: process is up (no external dependency checks, never rate-limited).
        endpoints.MapHealthChecks("/health/live", new HealthCheckOptions
        {
            Predicate = _ => false
        })
        .AllowAnonymous()
        .DisableRateLimiting()
        .WithMetadata(new AllowAnonymousJustificationAttribute("Infrastructure liveness probe for load balancers and monitors."));

        // Readiness: PostgreSQL database is reachable (never rate-limited).
        endpoints.MapHealthChecks("/health/ready", new HealthCheckOptions
        {
            Predicate = check => check.Tags.Contains("ready")
        })
        .AllowAnonymous()
        .DisableRateLimiting()
        .WithMetadata(new AllowAnonymousJustificationAttribute("Infrastructure readiness probe verifying PostgreSQL availability."));

        return endpoints;
    }
}
