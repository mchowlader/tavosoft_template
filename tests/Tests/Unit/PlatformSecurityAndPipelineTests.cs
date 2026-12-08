using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using TavoSoft.App.Common.Logging;
using TavoSoft.App.Common.Notifications;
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

    private sealed class StubHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "TavoSoft.App";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class StubHttpContextAccessor(HttpContext? context) : IHttpContextAccessor
    {
        public HttpContext? HttpContext { get; set; } = context;
    }

    [Fact]
    public void EmailOptionsAndPublicUrlBuilder_EnforceSafeConfigurationAndOriginRules()
    {
        EmailOptions defaultEmail = new();
        Assert.False(defaultEmail.IsSmtpConfigured);
        Assert.Empty(DtoValidator.Validate(defaultEmail));

        EmailOptions configuredEmail = new() { Host = "smtp.example.com", Port = 587 };
        Assert.True(configuredEmail.IsSmtpConfigured);
        Assert.Empty(DtoValidator.Validate(configuredEmail));

        Assert.NotEmpty(DtoValidator.Validate(new EmailOptions { Port = 0 }));
        Assert.NotEmpty(DtoValidator.Validate(new EmailOptions { Port = 70000 }));

        DefaultHttpContext httpContext = new();
        httpContext.Request.Scheme = "https";
        httpContext.Request.Host = new HostString("evil.invalid");

        PublicUrlBuilder configuredProdBuilder = new(
            Microsoft.Extensions.Options.Options.Create(new EmailOptions { PublicBaseUrl = "https://portal.example.com/" }),
            new StubHttpContextAccessor(httpContext),
            new StubHostEnvironment(Environments.Production));
        Assert.Equal(
            "https://portal.example.com/staff/accept-invite?token=abc",
            configuredProdBuilder.Build("/staff/accept-invite?token=abc"));

        PublicUrlBuilder unconfiguredProdBuilder = new(
            Microsoft.Extensions.Options.Options.Create(new EmailOptions()),
            new StubHttpContextAccessor(httpContext),
            new StubHostEnvironment(Environments.Production));
        Assert.Equal(
            "/staff/accept-invite?token=abc",
            unconfiguredProdBuilder.Build("/staff/accept-invite?token=abc"));

        DefaultHttpContext devHttpContext = new();
        devHttpContext.Request.Scheme = "https";
        devHttpContext.Request.Host = new HostString("localhost", 7240);

        PublicUrlBuilder devBuilder = new(
            Microsoft.Extensions.Options.Options.Create(new EmailOptions()),
            new StubHttpContextAccessor(devHttpContext),
            new StubHostEnvironment(Environments.Development));
        Assert.Equal(
            "https://localhost:7240/staff/accept-invite?token=abc",
            devBuilder.Build("/staff/accept-invite?token=abc"));
    }

    [Fact]
    public void EmailTemplateBuilder_GeneratesEncodedHtmlButtonAndPlainTextFallback()
    {
        EmailMessage actionEmail = EmailTemplateBuilder.BuildActionEmail(
            toEmail: "staff@example.com",
            subject: "TavoSoft Staff Invitation",
            greeting: "Hello <script>alert(1)</script>,",
            introLine: "Accept your invite <b>now</b>.",
            actionLabel: "Accept Invitation",
            actionUrl: "https://app.example.com/staff/accept-invite?token=tok_123&a=1",
            expiryNote: "Expires in 24 hours.",
            manualToken: "tok_123");

        Assert.NotNull(actionEmail.HtmlBody);
        Assert.Contains("href=\"https://app.example.com/staff/accept-invite?token=tok_123&amp;a=1\"", actionEmail.HtmlBody, StringComparison.Ordinal);
        Assert.Contains(">Accept Invitation</a>", actionEmail.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", actionEmail.HtmlBody, StringComparison.Ordinal);
        Assert.DoesNotContain("<script>", actionEmail.HtmlBody, StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith(": tok_123", actionEmail.Body, StringComparison.Ordinal);

        EmailMessage notifyEmail = EmailTemplateBuilder.BuildNotificationEmail(
            toEmail: "user@example.com",
            subject: "Security Alert",
            greeting: "Hello <img>,",
            bodyLine: "Password updated.");

        Assert.NotNull(notifyEmail.HtmlBody);
        Assert.Contains("&lt;img&gt;", notifyEmail.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("Password updated.", notifyEmail.Body, StringComparison.Ordinal);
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

        // Static assets (/css/app.css, /js/app.js) must ALSO respond 200 even after IP hits rate limit
        foreach (string assetPath in new[] { "/css/app.css", "/js/app.js" })
        {
            using HttpRequestMessage assetReq = new(HttpMethod.Get, assetPath);
            assetReq.Headers.Add(AppTestFactory.TestRemoteIpHeader, "203.0.113.200");
            HttpResponseMessage assetResp = await client.SendAsync(assetReq);
            Assert.Equal(HttpStatusCode.OK, assetResp.StatusCode);
        }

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

    [Fact]
    public async Task SmtpEmailSender_RethrowsDeliveryExceptionsInsteadOfSwallowing()
    {
        SmtpEmailSender invalidSender = new(
            Microsoft.Extensions.Options.Options.Create(new EmailOptions
            {
                Host = string.Empty,
                Port = 587,
                FromAddress = "not-an-email"
            }),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<SmtpEmailSender>.Instance);

        await Assert.ThrowsAsync<FormatException>(() =>
            invalidSender.SendAsync(new EmailMessage("user@example.com", "Test Subject", "Plain body")));

        SmtpEmailSender missingHostSender = new(
            Microsoft.Extensions.Options.Options.Create(new EmailOptions
            {
                Host = string.Empty,
                Port = 587,
                FromAddress = "noreply@example.com"
            }),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<SmtpEmailSender>.Instance);

        await Assert.ThrowsAnyAsync<Exception>(() =>
            missingHostSender.SendAsync(new EmailMessage("user@example.com", "Test Subject", "Plain body")));
    }
}
