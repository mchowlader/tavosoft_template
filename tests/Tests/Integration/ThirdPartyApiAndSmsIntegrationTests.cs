using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TavoSoft.App.Common.Integrations;
using TavoSoft.App.Common.Jobs;
using TavoSoft.App.Common.Notifications;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Common.Storage;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;
using TavoSoft.App.Features.Audit;
using TavoSoft.App.Features.Auth;
using TavoSoft.App.Features.Roles;
using TavoSoft.App.Features.Staff;
using TavoSoft.Contracts.Features.Auth;
using TavoSoft.Contracts.Features.Roles;
using TavoSoft.Contracts.Features.Staff;
using TavoSoft.Tests.Infrastructure;
using Xunit;

namespace TavoSoft.Tests.Integration;

[Trait("Category", "PostgresIntegration")]
public sealed partial class ThirdPartyApiAndSmsIntegrationTests
{
    private const string StrongPassword = "T@voSoft!2026Alpha";

    [GeneratedRegex(@"<input[^>]*name=""__RequestVerificationToken""[^>]*value=""([^""]+)""", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex AntiforgeryInputRegex();

    [Fact]
    public async Task DatabaseSmsAndAdminViewer_RecordsApiLog_EnforcesRbac_SupportsBilingualUi_AndSetsUploadsCacheHeader()
    {
        RealPostgresFixture freshPostgres = new();
        await freshPostgres.InitializeAsync();

        try
        {
            await using AppTestFactory factory = new(freshPostgres.ConnectionString);
            Guid ownerId = await BootstrapOwnerAsync(factory);

            // 1. Verify /uploads/* serves immutable Cache-Control header
            byte[] tinyPng = Convert.FromBase64String(
                "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");
            string publicUploadUrl;
            await using (AsyncServiceScope storageScope = factory.Services.CreateAsyncScope())
            {
                IFileStorage storage = storageScope.ServiceProvider.GetRequiredService<IFileStorage>();
                using MemoryStream ms = new(tinyPng);
                Result<StoredFileResult> saved = await storage.SaveAsync(new SaveFileRequest(
                    Content: ms,
                    FileName: "logo.png",
                    Category: "logos",
                    Visibility: StorageVisibility.Public));
                Assert.True(saved.IsSuccess);
                publicUploadUrl = saved.Value.PublicUrl!;
            }

            using HttpClient anonClient = CreateBrowserClient(factory, "198.51.100.61");
            HttpResponseMessage uploadResp = await anonClient.GetAsync(new Uri(publicUploadUrl, UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, uploadResp.StatusCode);
            Assert.Contains("max-age=604800", uploadResp.Headers.CacheControl?.ToString() ?? string.Empty, StringComparison.OrdinalIgnoreCase);

            // 2. Owner signs in, opens /admin/api-logs, and sends a Test SMS via default DatabaseSmsProvider
            using HttpClient ownerClient = CreateBrowserClient(factory, "198.51.100.62");
            string loginHtml = await (await ownerClient.GetAsync(new Uri("/login", UriKind.Relative))).Content.ReadAsStringAsync();
            await PostFormAsync(
                ownerClient,
                "/login",
                ExtractAntiforgeryToken(loginHtml),
                new Dictionary<string, string>
                {
                    ["Input.Email"] = "owner@example.com",
                    ["Input.Password"] = StrongPassword
                });

            string formHtml = await (await ownerClient.GetAsync(new Uri("/admin/api-logs/test-sms", UriKind.Relative))).Content.ReadAsStringAsync();
            HttpResponseMessage sendResp = await PostFormAsync(
                ownerClient,
                "/admin/api-logs/test-sms",
                ExtractAntiforgeryToken(formHtml),
                new Dictionary<string, string>
                {
                    ["Input.PhoneNumber"] = "01712345678",
                    ["Input.Message"] = "Test OTP 654321"
                });
            Assert.Equal(HttpStatusCode.Redirect, sendResp.StatusCode);
            Assert.Equal("/admin/api-logs", sendResp.Headers.Location?.ToString());

            // 3. Verify row appears in /admin/api-logs (English & Bangla) and Detail page renders full request/response
            HttpResponseMessage listEn = await ownerClient.GetAsync(new Uri("/admin/api-logs?Search=01712345678", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, listEn.StatusCode);
            // Razor's HtmlEncoder always escapes '+' (as &#x2B;), so assert on the decoded text the user actually sees.
            string listEnHtml = WebUtility.HtmlDecode(await listEn.Content.ReadAsStringAsync());
            Assert.Contains("Sms.Database", listEnHtml, StringComparison.Ordinal);
            Assert.Contains("+8801712345678", listEnHtml, StringComparison.Ordinal);

            HttpResponseMessage listBn = await ownerClient.GetAsync(new Uri("/admin/api-logs?culture=bn&ui-culture=bn", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, listBn.StatusCode);
            string listBnHtml = await listBn.Content.ReadAsStringAsync();
            Assert.Contains("থার্ড-পার্টি API লগ", listBnHtml, StringComparison.Ordinal);

            Guid logId;
            await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
            {
                AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                ThirdPartyApiLog log = await db.ThirdPartyApiLogs.AsNoTracking().SingleAsync();
                logId = log.Id;
                Assert.Equal(ownerId, log.ActorUserId);
                Assert.True(log.IsSuccess);
                Assert.Contains("654321", log.RequestPayload, StringComparison.Ordinal);
            }

            HttpResponseMessage detailResp = await ownerClient.GetAsync(new Uri($"/admin/api-logs/{logId}", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, detailResp.StatusCode);
            string detailHtml = await detailResp.Content.ReadAsStringAsync();
            Assert.Contains("654321", detailHtml, StringComparison.Ordinal);
            Assert.Contains("owner@example.com", detailHtml, StringComparison.Ordinal);

            // 4. Staff with logs.view ONLY can view logs, cannot see Send Test SMS button, and is denied POST /admin/api-logs/test-sms
            string viewerEmail = $"logviewer-{Guid.NewGuid():N}@example.com";
            await CreateActiveStaffAsync(factory, ownerId, viewerEmail, [LogsPermissions.View]);

            using HttpClient viewerClient = CreateBrowserClient(factory, "198.51.100.63");
            HttpResponseMessage viewerLogin = await viewerClient.PostAsJsonAsync(
                new Uri("/test/auth/staff-login", UriKind.Relative),
                new LoginRequest { Email = viewerEmail, Password = StrongPassword });
            Assert.Equal(HttpStatusCode.OK, viewerLogin.StatusCode);

            HttpResponseMessage viewerList = await viewerClient.GetAsync(new Uri("/admin/api-logs", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, viewerList.StatusCode);
            string viewerListHtml = await viewerList.Content.ReadAsStringAsync();
            Assert.DoesNotContain("/admin/api-logs/test-sms", viewerListHtml, StringComparison.Ordinal);

            HttpResponseMessage viewerGetTestSms = await viewerClient.GetAsync(new Uri("/admin/api-logs/test-sms", UriKind.Relative));
            Assert.Equal(HttpStatusCode.Redirect, viewerGetTestSms.StatusCode);
            Assert.Contains("/access-denied", viewerGetTestSms.Headers.Location?.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            await freshPostgres.DisposeAsync();
        }
    }

    [Fact]
    public async Task SmsNetBd_RedactsLiveApiKey_CapturesHttp200Error421_SurvivesOuterDbRollback_AndLogsInboundWebhooks()
    {
        RealPostgresFixture freshPostgres = new();
        await freshPostgres.InitializeAsync();

        try
        {
            StubSmsNetBdTransport stubTransport = new();
            await using WebApplicationFactory<TavoSoft.App.AppAssembly> factory = new AppTestFactory(freshPostgres.ConnectionString)
                .WithWebHostBuilder(builder =>
                {
                    builder.ConfigureAppConfiguration((_, cfg) =>
                    {
                        cfg.AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
                        {
                            ["Sms:Provider"] = "SmsNetBd",
                            ["Sms:BaseUrl"] = "https://api.sms.net.bd",
                            ["Sms:ApiKey"] = "TOP_SECRET_SMS_NET_BD_KEY",
                            ["Sms:SenderId"] = "TavoSoft"
                        });
                    });

                    builder.ConfigureServices(services =>
                    {
                        services.AddHttpClient(SmsNetBdProvider.HttpClientName)
                            .ConfigurePrimaryHttpMessageHandler(() => stubTransport);
                    });
                });

            _ = factory.Services;

            // 1. Simulate sms.net.bd trial restriction: HTTP 200 OK with {"error": 421} inside an outer DB transaction that ROLLS BACK!
            stubTransport.NextStatusCode = HttpStatusCode.OK;
            stubTransport.NextResponseJson = """{"error":421,"msg":"You can only send sms to your registered phone number until first balance recharge"}""";

            await using (AsyncServiceScope txScope = factory.Services.CreateAsyncScope())
            {
                AppDbContext outerDb = txScope.ServiceProvider.GetRequiredService<AppDbContext>();
                ISmsGateway smsGateway = txScope.ServiceProvider.GetRequiredService<ISmsGateway>();

                // EnableRetryOnFailure forbids raw user transactions; run the outer unit through the execution strategy like TransactionRunner does.
                IExecutionStrategy strategy = outerDb.Database.CreateExecutionStrategy();
                await strategy.ExecuteAsync(async () =>
                {
                    outerDb.ChangeTracker.Clear();
                    await using IDbContextTransaction tx = await outerDb.Database.BeginTransactionAsync();
                    outerDb.Categories.Add(new Category
                    {
                        Id = Guid.CreateVersion7(),
                        Name = "RolledBackCategory",
                        Slug = "rolled-back-category",
                        DisplayOrder = 1,
                        IsActive = true
                    });
                    await outerDb.SaveChangesAsync();

                    Result<SmsSendResult> failRes = await smsGateway.DispatchAsync(
                        new SmsMessage("01812345678", "Your OTP is 112233"));
                    Assert.True(failRes.IsFailure);
                    Assert.Equal("sms.gateway_error.421", failRes.Error!.Code);

                    // Roll back the outer transaction completely
                    await tx.RollbackAsync();
                });
            }

            // Outer category was rolled back, BUT the 3rd-party API incident log MUST survive with api_key redacted!
            await using (AsyncServiceScope verifyScope = factory.Services.CreateAsyncScope())
            {
                AppDbContext db = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
                Assert.False(await db.Categories.AnyAsync(c => c.Slug == "rolled-back-category"));

                ThirdPartyApiLog incident = await db.ThirdPartyApiLogs.AsNoTracking().SingleAsync();
                Assert.Equal(ThirdPartyApiDirection.Outbound, incident.Direction);
                Assert.Equal("Sms.SmsNetBd", incident.ApiName);
                Assert.Equal("SendSms", incident.Operation);
                Assert.Equal("POST", incident.HttpMethod);
                Assert.Equal("https://api.sms.net.bd/sendsms", incident.Endpoint);
                Assert.Equal(200, incident.ResponseStatusCode);
                Assert.False(incident.IsSuccess);
                Assert.Equal("421", incident.ErrorCode);
                Assert.Equal("+8801812345678", incident.TargetIdentifier);
                Assert.NotNull(incident.RequestPayload);
                Assert.DoesNotContain("TOP_SECRET_SMS_NET_BD_KEY", incident.RequestPayload, StringComparison.Ordinal);
                Assert.Contains("api_key=[REDACTED]", incident.RequestPayload, StringComparison.Ordinal);
                Assert.Contains("to=8801812345678", incident.RequestPayload, StringComparison.Ordinal);
                Assert.Contains("421", incident.ResponsePayload, StringComparison.Ordinal);
            }

            // 2. Simulate successful sms.net.bd delivery: HTTP 200 with {"error": 0, "data": {"request_id": 778899}}
            stubTransport.NextStatusCode = HttpStatusCode.OK;
            stubTransport.NextResponseJson = """{"error":0,"msg":"Request successfully submitted","data":{"request_id":778899}}""";

            await using (AsyncServiceScope okScope = factory.Services.CreateAsyncScope())
            {
                ISmsGateway smsGateway = okScope.ServiceProvider.GetRequiredService<ISmsGateway>();
                Result<SmsSendResult> okRes = await smsGateway.DispatchAsync(
                    new SmsMessage("01711223344", "Order confirmed"));
                Assert.True(okRes.IsSuccess);
                Assert.Equal("778899", okRes.Value.ExternalReferenceId);
            }

            // 3. Verify Inbound [LogThirdPartyInbound] filter logs exposed webhook request & response with secret header redaction
            await using (AsyncServiceScope inboundScope = factory.Services.CreateAsyncScope())
            {
                DefaultHttpContext httpCtx = new()
                {
                    RequestServices = inboundScope.ServiceProvider,
                    TraceIdentifier = "inbound-corr-001"
                };
                httpCtx.Request.Method = "POST";
                httpCtx.Request.Path = "/webhooks/payment/callback";
                httpCtx.Request.QueryString = new QueryString("?signature=WEBHOOK_SIG_SECRET&order=ORD-101");
                httpCtx.Request.ContentType = "application/json";
                httpCtx.Request.Headers["X-Webhook-Secret"] = "INBOUND_HEADER_SECRET";
                byte[] reqBytes = Encoding.UTF8.GetBytes("""{"trxId":"TRX999","api_key":"PARTNER_KEY","status":"PAID"}""");
                httpCtx.Request.Body = new MemoryStream(reqBytes);
                using MemoryStream outboundSink = new();
                httpCtx.Response.Body = outboundSink;

                ActionContext actionCtx = new(httpCtx, new RouteData(), new ActionDescriptor { DisplayName = "PaymentWebhook" }, new ModelStateDictionary());
                ResourceExecutingContext executingCtx = new(actionCtx, [], []);
                LogThirdPartyInboundAttribute filter = new("Webhook.Payment", "PaymentCallback");

                await filter.OnResourceExecutionAsync(executingCtx, async () =>
                {
                    httpCtx.Response.StatusCode = StatusCodes.Status200OK;
                    httpCtx.Response.ContentType = "application/json";
                    await httpCtx.Response.WriteAsync("""{"ack":true}""");
                    return new ResourceExecutedContext(actionCtx, []);
                });

                AppDbContext db = inboundScope.ServiceProvider.GetRequiredService<AppDbContext>();
                ThirdPartyApiLog inboundLog = await db.ThirdPartyApiLogs
                    .AsNoTracking()
                    .SingleAsync(x => x.CorrelationId == "inbound-corr-001");

                Assert.Equal(ThirdPartyApiDirection.Inbound, inboundLog.Direction);
                Assert.Equal("Webhook.Payment", inboundLog.ApiName);
                Assert.Equal("PaymentCallback", inboundLog.Operation);
                Assert.True(inboundLog.IsSuccess);
                Assert.DoesNotContain("WEBHOOK_SIG_SECRET", inboundLog.Endpoint, StringComparison.Ordinal);
                Assert.DoesNotContain("INBOUND_HEADER_SECRET", inboundLog.RequestHeaders ?? string.Empty, StringComparison.Ordinal);
                Assert.DoesNotContain("PARTNER_KEY", inboundLog.RequestPayload ?? string.Empty, StringComparison.Ordinal);
                Assert.Contains("TRX999", inboundLog.RequestPayload ?? string.Empty, StringComparison.Ordinal);
                Assert.Contains("ack", inboundLog.ResponsePayload ?? string.Empty, StringComparison.Ordinal);

                // 4. Verify MaintenanceCleanupService deletes aged third_party_api_logs beyond retention window
                await db.ThirdPartyApiLogs
                    .Where(x => x.Id == inboundLog.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.OccurredAtUtc, DateTimeOffset.UtcNow.AddDays(-120)));

                MaintenanceCleanupService cleanup = inboundScope.ServiceProvider.GetRequiredService<MaintenanceCleanupService>();
                MaintenanceCleanupSummary cleanupSummary = await cleanup.RunCleanupAsync();
                Assert.True(cleanupSummary.DeletedThirdPartyApiLogs >= 1);
                Assert.False(await db.ThirdPartyApiLogs.AnyAsync(x => x.Id == inboundLog.Id));
            }
        }
        finally
        {
            await freshPostgres.DisposeAsync();
        }
    }

    private sealed class StubSmsNetBdTransport : HttpMessageHandler
    {
        public HttpStatusCode NextStatusCode { get; set; } = HttpStatusCode.OK;
        public string NextResponseJson { get; set; } = """{"error":0,"msg":"OK","data":{"request_id":1}}""";

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            // Verify API key is NEVER leaked in URL query string
            Assert.DoesNotContain("api_key", request.RequestUri?.Query ?? string.Empty, StringComparison.OrdinalIgnoreCase);

            HttpResponseMessage resp = new(NextStatusCode)
            {
                Content = new StringContent(NextResponseJson, Encoding.UTF8, "application/json")
            };
            return Task.FromResult(resp);
        }
    }

    private static async Task<Guid> BootstrapOwnerAsync(AppTestFactory factory)
    {
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        BootstrapOwnerHandler bootstrap = scope.ServiceProvider.GetRequiredService<BootstrapOwnerHandler>();
        Result<Guid> res = await bootstrap.HandleAsync(new BootstrapOwnerRequest
        {
            FullName = "Platform Owner",
            Email = "owner@example.com",
            Password = StrongPassword
        });
        Assert.True(res.IsSuccess);
        return res.Value;
    }

    private static async Task CreateActiveStaffAsync(
        AppTestFactory factory,
        Guid ownerId,
        string email,
        IReadOnlyList<string> permissionKeys)
    {
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        CreateRoleHandler createRole = scope.ServiceProvider.GetRequiredService<CreateRoleHandler>();
        InviteStaffHandler inviteStaff = scope.ServiceProvider.GetRequiredService<InviteStaffHandler>();
        AcceptStaffInviteHandler acceptInvite = scope.ServiceProvider.GetRequiredService<AcceptStaffInviteHandler>();

        Result<Guid> roleRes = await createRole.HandleAsync(new CreateRoleRequest
        {
            Name = $"Role-{Guid.NewGuid():N}"[..20],
            Description = "Test role",
            PermissionCodes = permissionKeys
        });
        Assert.True(roleRes.IsSuccess);

        Result<StaffInviteResultDto> inviteRes = await inviteStaff.HandleAsync(ownerId, new InviteStaffRequest
        {
            FullName = "Test Staff",
            Email = email,
            RoleIds = [roleRes.Value]
        });
        Assert.True(inviteRes.IsSuccess);

        string token = factory.EmailSink.ExtractTokenFromLatestEmail(email);
        Result acceptRes = await acceptInvite.HandleAsync(new AcceptStaffInviteRequest
        {
            Token = token,
            Password = StrongPassword
        });
        Assert.True(acceptRes.IsSuccess);
    }

    private static HttpClient CreateBrowserClient(AppTestFactory factory, string clientIp)
    {
        HttpClient client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });
        client.DefaultRequestHeaders.Add(AppTestFactory.TestRemoteIpHeader, clientIp);
        return client;
    }

    private static string ExtractAntiforgeryToken(string html)
    {
        Match match = AntiforgeryInputRegex().Match(html);
        Assert.True(match.Success, "Expected __RequestVerificationToken in HTML.");
        return match.Groups[1].Value;
    }

    private static async Task<HttpResponseMessage> PostFormAsync(
        HttpClient client,
        string url,
        string csrfToken,
        Dictionary<string, string> fields)
    {
        Dictionary<string, string> payload = new(fields, StringComparer.Ordinal)
        {
            ["__RequestVerificationToken"] = csrfToken
        };
        using FormUrlEncodedContent content = new(payload);
        return await client.PostAsync(new Uri(url, UriKind.Relative), content);
    }
}
