using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using TavoSoft.App.Common.Logging;
using TavoSoft.App.Common.Options;
using TavoSoft.Contracts.Common.Validation;
using TavoSoft.Tests.Infrastructure;
using Xunit;

namespace TavoSoft.Tests.Unit;

public sealed class PlatformSecurityAndPipelineTests
{
    private sealed class InMemoryLogSink : ILogEventSink
    {
        public List<LogEvent> Events { get; } = [];
        public void Emit(LogEvent logEvent) => Events.Add(logEvent);
    }

    private sealed record SecretPayload(string Username, string Password, string AccessToken);

    private sealed class ThrowingGetterPayload(string username, string password)
    {
        public string Username { get; } = username;
        public string Password { get; } = password;
        public string Broken => throw new InvalidOperationException($"Getter exploded for {Username}");
    }

    [Fact]
    public void ProxyOptions_RejectsMalformedEntriesAndWildcardZeroPrefix()
    {
        ProxyOptions invalidProxy = new();
        invalidProxy.KnownProxies.Add("not-an-ip");
        Assert.NotEmpty(DtoValidator.Validate(invalidProxy));

        ProxyOptions invalidCidr = new();
        invalidCidr.KnownNetworks.Add("10.10.0.1");
        Assert.NotEmpty(DtoValidator.Validate(invalidCidr));

        ProxyOptions wildcardV4 = new();
        wildcardV4.KnownNetworks.Add("0.0.0.0/0");
        Assert.NotEmpty(DtoValidator.Validate(wildcardV4));

        ProxyOptions wildcardV6 = new();
        wildcardV6.KnownNetworks.Add("::/0");
        Assert.NotEmpty(DtoValidator.Validate(wildcardV6));

        ProxyOptions valid = new();
        valid.KnownProxies.Add("10.0.0.5");
        valid.KnownNetworks.Add("10.10.0.0/24");
        Assert.Empty(DtoValidator.Validate(valid));
    }

    [Fact]
    public void SerilogRedactionPolicy_RedactsSensitivePropertiesAndStructuredObjects()
    {
        InMemoryLogSink sink = new();
        SensitiveDataRedactionPolicy policy = new();

        using Logger logger = new LoggerConfiguration()
            .Destructure.With(policy)
            .Enrich.With(policy)
            .WriteTo.Sink(sink)
            .CreateLogger();

        logger.Information(
            "Auth event for {@Payload}, dict {@Dict}, kvp {@Pair}, list {@List}, throwing {@Broken} with {Authorization} and {Cookie}",
            new SecretPayload("alice", "SuperSecretPass!", "jwt_secret_value"),
            new Dictionary<string, string> { ["Password"] = "DICT_SECRET_1", ["User"] = "alice" },
            new KeyValuePair<string, string>("Password", "KVP_SECRET_2"),
            new List<SecretPayload> { new("carol", "LIST_SECRET_3", "LIST_TOKEN_4") },
            new ThrowingGetterPayload("bob", "THROWING_SECRET"),
            "Bearer topsecret",
            "__Host-Session=cookie_val");

        LogEvent evt = Assert.Single(sink.Events);
        string rendered = evt.RenderMessage(System.Globalization.CultureInfo.InvariantCulture);

        Assert.Contains("alice", rendered, StringComparison.Ordinal);
        Assert.Contains("carol", rendered, StringComparison.Ordinal);
        Assert.Contains("bob", rendered, StringComparison.Ordinal);
        Assert.Contains("[UNAVAILABLE]", rendered, StringComparison.Ordinal);
        Assert.DoesNotContain("SuperSecretPass!", rendered, StringComparison.Ordinal);
        Assert.DoesNotContain("jwt_secret_value", rendered, StringComparison.Ordinal);
        Assert.DoesNotContain("DICT_SECRET_1", rendered, StringComparison.Ordinal);
        Assert.DoesNotContain("KVP_SECRET_2", rendered, StringComparison.Ordinal);
        Assert.DoesNotContain("LIST_SECRET_3", rendered, StringComparison.Ordinal);
        Assert.DoesNotContain("LIST_TOKEN_4", rendered, StringComparison.Ordinal);
        Assert.DoesNotContain("THROWING_SECRET", rendered, StringComparison.Ordinal);
        Assert.DoesNotContain("Bearer topsecret", rendered, StringComparison.Ordinal);
        Assert.DoesNotContain("cookie_val", rendered, StringComparison.Ordinal);
        Assert.Contains("[REDACTED]", rendered, StringComparison.Ordinal);

        // KeyValuePair must keep its "Password" key name while redacting the value (not backwards!)
        Assert.Contains("Key: \"Password\", Value: \"[REDACTED]\"", rendered, StringComparison.Ordinal);

        // Must NOT false-positive redact benign properties such as WebRootPath (contains "otP" across word boundary)
        Assert.False(SensitiveDataRedactionPolicy.IsSensitiveName("WebRootPath"));
        Assert.True(SensitiveDataRedactionPolicy.IsSensitiveName("OtpCode"));
        Assert.True(SensitiveDataRedactionPolicy.IsSensitiveName("invite_token"));
    }

    [Fact]
    public void ProductionStartup_FailsClosed_WhenAllowedHostsIsEmptyOrWildcard()
    {
        string tempKeysPath = Path.Combine(Path.GetTempPath(), $"tavosoft-dp-{Guid.NewGuid():N}");

        using AppTestFactory emptyHostsFactory = new(
            connectionString: "Host=127.0.0.1;Port=1;Database=unused",
            environmentName: "Production",
            allowedHosts: "",
            dataProtectionKeysPath: tempKeysPath);

        Assert.Throws<InvalidOperationException>(() => emptyHostsFactory.CreateClient());

        using AppTestFactory wildcardHostsFactory = new(
            connectionString: "Host=127.0.0.1;Port=1;Database=unused",
            environmentName: "Production",
            allowedHosts: "*",
            dataProtectionKeysPath: tempKeysPath);

        Assert.Throws<InvalidOperationException>(() => wildcardHostsFactory.CreateClient());
    }

    [Fact]
    public void ProductionStartup_FailsClosed_WhenDataProtectionKeysPathIsMissing()
    {
        using AppTestFactory missingKeysFactory = new(
            connectionString: "Host=127.0.0.1;Port=1;Database=unused",
            environmentName: "Production",
            allowedHosts: "example.com",
            dataProtectionKeysPath: null);

        Assert.Throws<InvalidOperationException>(() => missingKeysFactory.CreateClient());
    }

    [Fact]
    public async Task Pipeline_HonorsDeferredProxyAndRateLimitConfig_AndEmitsProblemJson()
    {
        // Port 1 is closed locally — proves non-DB HTTP pipeline tests + fast-fail DB outage behavior.
        await using AppTestFactory factory = new(
            connectionString: "Host=127.0.0.1;Port=1;Database=unused",
            publicRateLimit: 2);
        using HttpClient client = factory.CreateClient();

        // 1. ForwardedHeaders lazy binding (#1): untrusted spoof ignored, trusted 10.10.0.0/24 honored
        using HttpRequestMessage spoofed = new(HttpMethod.Get, "/test/whoami-ip");
        spoofed.Headers.Add(AppTestFactory.TestRemoteIpHeader, "203.0.113.50");
        spoofed.Headers.Add("X-Forwarded-For", "198.51.100.77");
        HttpResponseMessage spoofedResp = await client.SendAsync(spoofed);
        Assert.Equal(HttpStatusCode.OK, spoofedResp.StatusCode);
        JsonElement spoofedJson = await spoofedResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("203.0.113.50", spoofedJson.GetProperty("clientIp").GetString());

        using HttpRequestMessage trusted = new(HttpMethod.Get, "/test/whoami-ip");
        trusted.Headers.Add(AppTestFactory.TestRemoteIpHeader, "10.10.0.5");
        trusted.Headers.Add("X-Forwarded-For", "198.51.100.77");
        HttpResponseMessage trustedResp = await client.SendAsync(trusted);
        Assert.Equal(HttpStatusCode.OK, trustedResp.StatusCode);
        JsonElement trustedJson = await trustedResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("198.51.100.77", trustedJson.GetProperty("clientIp").GetString());

        // 2. Rate limiting lazy binding (#1), RFC 9457 Content-Type (#2), and /health/live exempt (#8)
        for (int i = 0; i < 2; i++)
        {
            using HttpRequestMessage okReq = new(HttpMethod.Get, "/test/whoami-ip");
            okReq.Headers.Add(AppTestFactory.TestRemoteIpHeader, "203.0.113.200");
            HttpResponseMessage okResp = await client.SendAsync(okReq);
            Assert.Equal(HttpStatusCode.OK, okResp.StatusCode);
        }

        using HttpRequestMessage limitedReq = new(HttpMethod.Get, "/test/whoami-ip");
        limitedReq.Headers.Add(AppTestFactory.TestRemoteIpHeader, "203.0.113.200");
        HttpResponseMessage limitedResp = await client.SendAsync(limitedReq);
        Assert.Equal(HttpStatusCode.TooManyRequests, limitedResp.StatusCode);
        Assert.Equal("application/problem+json", limitedResp.Content.Headers.ContentType?.MediaType);
        Assert.True(limitedResp.Headers.Contains("Retry-After"));

        // Health endpoint must still respond 200 even after IP hits rate limit
        using HttpRequestMessage healthReq = new(HttpMethod.Get, "/health/live");
        healthReq.Headers.Add(AppTestFactory.TestRemoteIpHeader, "203.0.113.200");
        HttpResponseMessage healthResp = await client.SendAsync(healthReq);
        Assert.Equal(HttpStatusCode.OK, healthResp.StatusCode);

        // 3. GlobalExceptionHandler: fails fast (< 5s) when DB is unreachable, returns application/problem+json, hides stack trace (#2, #6)
        Stopwatch sw = Stopwatch.StartNew();
        using HttpRequestMessage boomReq = new(HttpMethod.Get, "/test/boom");
        boomReq.Headers.Add("Accept", "application/json");
        boomReq.Headers.Add(AppTestFactory.TestRemoteIpHeader, "203.0.113.201");
        HttpResponseMessage boomResp = await client.SendAsync(boomReq);
        sw.Stop();

        Assert.Equal(HttpStatusCode.InternalServerError, boomResp.StatusCode);
        Assert.Equal("application/problem+json", boomResp.Content.Headers.ContentType?.MediaType);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5), $"Expected fast-fail < 5s when DB unreachable, took {sw.Elapsed}.");
        string boomBody = await boomResp.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Sensitive internal database detail", boomBody, StringComparison.Ordinal);

        // 4. Security Headers & Deny-by-Default
        Assert.False(healthResp.Headers.Contains("Server"));
        Assert.Equal("nosniff", healthResp.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", healthResp.Headers.GetValues("X-Frame-Options").Single());
        string csp = healthResp.Headers.GetValues("Content-Security-Policy").Single();
        Assert.Contains("script-src 'self' 'nonce-", csp, StringComparison.Ordinal);
        Assert.DoesNotContain("unsafe-inline", csp, StringComparison.Ordinal);

        HttpResponseMessage protectedResp = await client.GetAsync(new Uri("/test/protected", UriKind.Relative));
        Assert.Equal(HttpStatusCode.Unauthorized, protectedResp.StatusCode);
    }
}
