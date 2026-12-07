using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;
using TavoSoft.Contracts.Common;
using TavoSoft.Tests.Infrastructure;
using Xunit;

namespace TavoSoft.Tests.Integration;

[Trait("Category", "PostgresIntegration")]
public sealed class FoundationIntegrationTests(RealPostgresFixture postgres) : IClassFixture<RealPostgresFixture>
{
    [Fact]
    public async Task HealthEndpoints_Return200Ok_AgainstRealPostgreSql()
    {
        await using AppTestFactory factory = new(postgres);
        using HttpClient client = factory.CreateClient();

        HttpResponseMessage live = await client.GetAsync(new Uri("/health/live", UriKind.Relative));
        HttpResponseMessage ready = await client.GetAsync(new Uri("/health/ready", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
    }

    [Fact]
    public async Task SecurityHeaders_AndUniqueCspNonce_AreApplied_AndServerHeaderRemoved()
    {
        await using AppTestFactory factory = new(postgres);
        using HttpClient client = factory.CreateClient();

        HttpResponseMessage r1 = await client.GetAsync(new Uri("/health/live", UriKind.Relative));
        HttpResponseMessage r2 = await client.GetAsync(new Uri("/health/live", UriKind.Relative));

        Assert.False(r1.Headers.Contains("Server"));
        Assert.Equal("nosniff", r1.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", r1.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("strict-origin-when-cross-origin", r1.Headers.GetValues("Referrer-Policy").Single());
        Assert.True(r1.Headers.Contains("Permissions-Policy"));

        string csp1 = r1.Headers.GetValues("Content-Security-Policy").Single();
        string csp2 = r2.Headers.GetValues("Content-Security-Policy").Single();

        Assert.Contains("script-src 'self' 'nonce-", csp1, StringComparison.Ordinal);
        Assert.Contains("frame-ancestors 'none'", csp1, StringComparison.Ordinal);
        Assert.DoesNotContain("unsafe-inline", csp1, StringComparison.Ordinal);
        Assert.DoesNotContain("unsafe-eval", csp1, StringComparison.Ordinal);
        Assert.NotEqual(csp1, csp2);
    }

    [Fact]
    public async Task DenyByDefault_RejectsUnauthenticatedProtectedAndUnmappedRoutes()
    {
        await using AppTestFactory factory = new(postgres);
        using HttpClient client = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        HttpResponseMessage protectedResp = await client.GetAsync(new Uri("/test/protected", UriKind.Relative));

        using HttpRequestMessage apiUnmappedReq = new(HttpMethod.Get, "/does-not-exist");
        apiUnmappedReq.Headers.Add("Accept", "application/json");
        HttpResponseMessage apiUnmappedResp = await client.SendAsync(apiUnmappedReq);

        HttpResponseMessage browserUnmappedResp = await client.GetAsync(new Uri("/does-not-exist", UriKind.Relative));

        Assert.Equal(HttpStatusCode.Unauthorized, protectedResp.StatusCode);
        Assert.True(
            apiUnmappedResp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.NotFound,
            $"Expected 401 or 404, got {apiUnmappedResp.StatusCode}.");
        Assert.Equal(HttpStatusCode.Redirect, browserUnmappedResp.StatusCode);
        Assert.Contains("/login", browserUnmappedResp.Headers.Location?.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ForwardedHeaders_IgnoresSpoofedHeaderFromUntrustedPeer_AndHonorsTrustedProxy()
    {
        await using AppTestFactory factory = new(postgres);
        using HttpClient client = factory.CreateClient();

        // Untrusted internet peer trying to spoof X-Forwarded-For
        using HttpRequestMessage untrustedReq = new(HttpMethod.Get, "/test/whoami-ip");
        untrustedReq.Headers.Add(AppTestFactory.TestRemoteIpHeader, "203.0.113.50");
        untrustedReq.Headers.Add("X-Forwarded-For", "198.51.100.77");

        HttpResponseMessage untrustedResp = await client.SendAsync(untrustedReq);
        Assert.Equal(HttpStatusCode.OK, untrustedResp.StatusCode);
        JsonElement untrustedJson = await untrustedResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("203.0.113.50", untrustedJson.GetProperty("clientIp").GetString());

        // Configured trusted proxy inside Proxy:KnownNetworks (10.10.0.0/24)
        using HttpRequestMessage trustedReq = new(HttpMethod.Get, "/test/whoami-ip");
        trustedReq.Headers.Add(AppTestFactory.TestRemoteIpHeader, "10.10.0.5");
        trustedReq.Headers.Add("X-Forwarded-For", "198.51.100.77");

        HttpResponseMessage trustedResp = await client.SendAsync(trustedReq);
        Assert.Equal(HttpStatusCode.OK, trustedResp.StatusCode);
        JsonElement trustedJson = await trustedResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("198.51.100.77", trustedJson.GetProperty("clientIp").GetString());
    }

    [Fact]
    public async Task GlobalExceptionHandler_PersistsSanitizedErrorLogInPostgreSql_AndHidesStackTrace()
    {
        await using AppTestFactory factory = new(postgres);
        using HttpClient client = factory.CreateClient();

        using HttpRequestMessage req = new(HttpMethod.Get, "/test/boom?token=super_secret_tok&page=1");
        req.Headers.Add("Accept", "application/json");
        req.Headers.Add(AppTestFactory.TestRemoteIpHeader, "10.10.0.5");
        req.Headers.Add("X-Forwarded-For", "198.51.100.88");

        HttpResponseMessage resp = await client.SendAsync(req);

        Assert.Equal(HttpStatusCode.InternalServerError, resp.StatusCode);
        Assert.Equal("application/problem+json", resp.Content.Headers.ContentType?.MediaType);
        string body = await resp.Content.ReadAsStringAsync();

        // Client MUST NOT receive internal exception message or stack trace
        Assert.DoesNotContain("Sensitive internal database detail", body, StringComparison.Ordinal);
        Assert.DoesNotContain("InvalidOperationException", body, StringComparison.Ordinal);

        JsonElement problem = JsonSerializer.Deserialize<JsonElement>(body);
        string? requestId = problem.GetProperty("requestId").GetString();
        Assert.False(string.IsNullOrWhiteSpace(requestId));

        // Verify persisted row in PostgreSQL error_logs with real IP & redacted query string
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        ErrorLog? saved = await db.ErrorLogs
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.RequestId == requestId);

        Assert.NotNull(saved);
        Assert.Equal("/test/boom", saved.RequestPath);
        Assert.Equal("198.51.100.88", saved.ClientIp?.ToString());
        Assert.Equal(500, saved.StatusCode);
        Assert.Contains("token=[REDACTED]", saved.QueryString, StringComparison.Ordinal);
        Assert.DoesNotContain("super_secret_tok", saved.QueryString, StringComparison.Ordinal);
        Assert.Contains("Sensitive internal database detail", saved.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PaginationExtension_QueriesRealPostgreSql_WithStrictProjectionAndTotalCount()
    {
        await using AppTestFactory factory = new(postgres);
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        string batchTag = $"pg-test-{Guid.NewGuid():N}";
        DateTimeOffset now = DateTimeOffset.UtcNow;

        for (int i = 1; i <= 5; i++)
        {
            db.ErrorLogs.Add(new ErrorLog
            {
                Id = Guid.CreateVersion7(),
                OccurredAtUtc = now.AddSeconds(i),
                RequestId = $"{batchTag}-{i}",
                HttpMethod = "GET",
                RequestPath = "/test/page",
                ExceptionType = "TestException",
                Message = $"Error {i}",
                StatusCode = 500
            });
        }

        await db.SaveChangesAsync();

        PagedRequest request = new() { Page = 2, PageSize = 2 };
        PagedResult<string> paged = await db.ErrorLogs
            .AsNoTracking()
            .Where(x => x.RequestId.StartsWith(batchTag))
            .OrderBy(x => x.OccurredAtUtc)
            .Select(x => x.RequestId)
            .ToPagedResultAsync(request);

        Assert.Equal(5, paged.TotalCount);
        Assert.Equal(3, paged.TotalPages);
        Assert.Equal(2, paged.Items.Count);
        Assert.Equal($"{batchTag}-3", paged.Items[0]);
        Assert.Equal($"{batchTag}-4", paged.Items[1]);
        Assert.True(paged.HasPrevious);
        Assert.True(paged.HasNext);
    }

    [Fact]
    public async Task RateLimiting_Returns429WithRetryAfterAndProblemDetails_WhenExceeded()
    {
        await using AppTestFactory factory = new(postgres, publicRateLimit: 2);
        using HttpClient client = factory.CreateClient();

        HttpResponseMessage r1 = await SendFromIpAsync(client, "203.0.113.99");
        HttpResponseMessage r2 = await SendFromIpAsync(client, "203.0.113.99");
        HttpResponseMessage r3 = await SendFromIpAsync(client, "203.0.113.99");
        HttpResponseMessage otherIp = await SendFromIpAsync(client, "203.0.113.100");

        Assert.Equal(HttpStatusCode.OK, r1.StatusCode);
        Assert.Equal(HttpStatusCode.OK, r2.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, r3.StatusCode);
        Assert.True(r3.Headers.Contains("Retry-After"));
        Assert.Equal("application/problem+json", r3.Content.Headers.ContentType?.MediaType);
        Assert.Equal(HttpStatusCode.OK, otherIp.StatusCode);
    }

    private static async Task<HttpResponseMessage> SendFromIpAsync(HttpClient client, string ip)
    {
        using HttpRequestMessage req = new(HttpMethod.Get, "/test/whoami-ip");
        req.Headers.Add(AppTestFactory.TestRemoteIpHeader, ip);
        return await client.SendAsync(req);
    }
}
