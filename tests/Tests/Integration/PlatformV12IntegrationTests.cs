using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TavoSoft.App.Common.Jobs;
using TavoSoft.App.Common.Notifications;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;
using TavoSoft.App.Features.Auth;
using TavoSoft.App.Features.Contacts;
using TavoSoft.App.Features.Customers;
using TavoSoft.App.Features.Roles;
using TavoSoft.App.Features.Staff;
using TavoSoft.Contracts.Features.Auth;
using TavoSoft.Contracts.Features.Contacts;
using TavoSoft.Contracts.Features.Customers;
using TavoSoft.Contracts.Features.Roles;
using TavoSoft.Contracts.Features.Staff;
using TavoSoft.Tests.Infrastructure;
using Xunit;

namespace TavoSoft.Tests.Integration;

[Trait("Category", "PostgresIntegration")]
public sealed partial class PlatformV12IntegrationTests
{
    private const string StrongPassword = "T@voSoft!2026Alpha";

    [GeneratedRegex(@"<input[^>]*name=""__RequestVerificationToken""[^>]*value=""([^""]+)""", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex AntiforgeryInputRegex();

    [Fact]
    public async Task PublicRegistrationDisabled_BlocksRegisterRoutesLoginLinkAndHandler()
    {
        RealPostgresFixture freshPostgres = new();
        await freshPostgres.InitializeAsync();

        try
        {
            await using AppTestFactory factory = new(
                freshPostgres.ConnectionString,
                allowPublicRegistration: false);

            using HttpClient anonClient = CreateBrowserClient(factory, "198.51.100.41");

            HttpResponseMessage getRegister = await anonClient.GetAsync(new Uri("/register", UriKind.Relative));
            Assert.Equal(HttpStatusCode.NotFound, getRegister.StatusCode);

            string loginHtml = await (await anonClient.GetAsync(new Uri("/login", UriKind.Relative))).Content.ReadAsStringAsync();
            Assert.DoesNotContain("/register", loginHtml, StringComparison.Ordinal);

            HttpResponseMessage postRegister = await PostFormAsync(
                anonClient,
                "/register",
                ExtractAntiforgeryToken(loginHtml),
                new Dictionary<string, string>
                {
                    ["Input.FullName"] = "Blocked Visitor",
                    ["Input.Email"] = "blocked@example.com",
                    ["Input.Password"] = StrongPassword,
                    ["Input.ConfirmPassword"] = StrongPassword
                });
            Assert.Equal(HttpStatusCode.NotFound, postRegister.StatusCode);

            await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
            RegisterVisitorHandler handler = scope.ServiceProvider.GetRequiredService<RegisterVisitorHandler>();
            Result<Guid> handlerRes = await handler.HandleAsync(new RegisterVisitorRequest
            {
                FullName = "Blocked Visitor",
                Email = "blocked2@example.com",
                Password = StrongPassword
            });

            Assert.True(handlerRes.IsFailure);
            Assert.Equal("auth.registration_disabled", handlerRes.Error!.Code);

            // Toggling AllowPublicRegistration ON and OFF dynamically via /admin/settings DB form takes effect immediately without restart
            Guid ownerId = await BootstrapOwnerAsync(factory);
            using HttpClient ownerClient = CreateBrowserClient(factory, "198.51.100.40");
            string ownerLoginHtml = await (await ownerClient.GetAsync(new Uri("/login", UriKind.Relative))).Content.ReadAsStringAsync();
            await PostFormAsync(
                ownerClient,
                "/login",
                ExtractAntiforgeryToken(ownerLoginHtml),
                new Dictionary<string, string>
                {
                    ["Input.Email"] = "owner@example.com",
                    ["Input.Password"] = StrongPassword
                });

            string settingsHtml = await (await ownerClient.GetAsync(new Uri("/admin/settings", UriKind.Relative))).Content.ReadAsStringAsync();
            Assert.Contains("Input.AllowPublicRegistration", settingsHtml, StringComparison.Ordinal);

            using (MultipartFormDataContent enableForm = new())
            {
                enableForm.Add(new StringContent(ExtractAntiforgeryToken(settingsHtml)), "__RequestVerificationToken");
                enableForm.Add(new StringContent("TavoSoft Portal"), "Input.BusinessName");
                enableForm.Add(new StringContent("Reliable Platform Tagline"), "Input.Tagline");
                enableForm.Add(new StringContent("+8801710025023"), "Input.WhatsAppNumber");
                enableForm.Add(new StringContent("support@example.com"), "Input.SupportEmail");
                enableForm.Add(new StringContent("true"), "Input.AllowPublicRegistration");
                enableForm.Add(new StringContent("0"), "Input.RowVersion");

                HttpResponseMessage saveEnable = await ownerClient.PostAsync(new Uri("/admin/settings", UriKind.Relative), enableForm);
                Assert.Equal(HttpStatusCode.Redirect, saveEnable.StatusCode);
            }

            HttpResponseMessage getRegisterAfterEnable = await anonClient.GetAsync(new Uri("/register", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, getRegisterAfterEnable.StatusCode);

            uint currentRowVersion;
            await using (AsyncServiceScope rvScope = factory.Services.CreateAsyncScope())
            {
                AppDbContext db = rvScope.ServiceProvider.GetRequiredService<AppDbContext>();
                currentRowVersion = await db.SiteSettings.AsNoTracking().Select(s => s.RowVersion).SingleAsync();
            }

            string settingsHtml2 = await (await ownerClient.GetAsync(new Uri("/admin/settings", UriKind.Relative))).Content.ReadAsStringAsync();
            using (MultipartFormDataContent disableForm = new())
            {
                disableForm.Add(new StringContent(ExtractAntiforgeryToken(settingsHtml2)), "__RequestVerificationToken");
                disableForm.Add(new StringContent("TavoSoft Portal"), "Input.BusinessName");
                disableForm.Add(new StringContent("Reliable Platform Tagline"), "Input.Tagline");
                disableForm.Add(new StringContent("+8801710025023"), "Input.WhatsAppNumber");
                disableForm.Add(new StringContent("support@example.com"), "Input.SupportEmail");
                disableForm.Add(new StringContent("false"), "Input.AllowPublicRegistration");
                disableForm.Add(new StringContent(currentRowVersion.ToString(System.Globalization.CultureInfo.InvariantCulture)), "Input.RowVersion");

                HttpResponseMessage saveDisable = await ownerClient.PostAsync(new Uri("/admin/settings", UriKind.Relative), disableForm);
                Assert.Equal(HttpStatusCode.Redirect, saveDisable.StatusCode);
            }

            HttpResponseMessage getRegisterAfterDisable = await anonClient.GetAsync(new Uri("/register", UriKind.Relative));
            Assert.Equal(HttpStatusCode.NotFound, getRegisterAfterDisable.StatusCode);
            _ = ownerId;
        }
        finally
        {
            await freshPostgres.DisposeAsync();
        }
    }

    [Fact]
    public async Task CustomerAdmin_TracksLastLogin_EnforcesRbac_AndRevokesSessionOnDisable()
    {
        RealPostgresFixture freshPostgres = new();
        await freshPostgres.InitializeAsync();

        try
        {
            await using AppTestFactory factory = new(freshPostgres.ConnectionString);
            Guid ownerId = await BootstrapOwnerAsync(factory);

            // 1. Register and sign in a Customer so LastLoginAtUtc is recorded
            string customerEmail = $"cust-{Guid.NewGuid():N}@example.com";
            Guid customerId;
            await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
            {
                RegisterVisitorHandler reg = scope.ServiceProvider.GetRequiredService<RegisterVisitorHandler>();
                Result<Guid> regRes = await reg.HandleAsync(new RegisterVisitorRequest
                {
                    FullName = "Rahim Uddin",
                    Email = customerEmail,
                    PhoneNumber = "01710025023",
                    Password = StrongPassword
                });
                Assert.True(regRes.IsSuccess);
                customerId = regRes.Value;
            }

            using HttpClient customerClient = CreateBrowserClient(factory, "198.51.100.42");
            string customerLoginHtml = await (await customerClient.GetAsync(new Uri("/login", UriKind.Relative))).Content.ReadAsStringAsync();
            HttpResponseMessage custSignIn = await PostFormAsync(
                customerClient,
                "/login",
                ExtractAntiforgeryToken(customerLoginHtml),
                new Dictionary<string, string>
                {
                    ["Input.Email"] = customerEmail,
                    ["Input.Password"] = StrongPassword
                });
            Assert.Equal(HttpStatusCode.Redirect, custSignIn.StatusCode);
            Assert.Equal("/account", custSignIn.Headers.Location?.ToString());

            // Verify Customer can access /account and LastLoginAtUtc is saved
            HttpResponseMessage accountOk = await customerClient.GetAsync(new Uri("/account", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, accountOk.StatusCode);

            await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
            {
                AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                DateTimeOffset? lastLogin = await db.Users
                    .AsNoTracking()
                    .Where(u => u.Id == customerId)
                    .Select(u => u.LastLoginAtUtc)
                    .SingleAsync();
                Assert.NotNull(lastLogin);
            }

            // 2. Create a viewer-only Staff user (customers.view WITHOUT customers.disable)
            string viewerEmail = $"viewer-{Guid.NewGuid():N}@example.com";
            await CreateActiveStaffAsync(factory, ownerId, viewerEmail, [CustomersPermissions.View]);

            using HttpClient viewerClient = CreateBrowserClient(factory, "198.51.100.43");
            HttpResponseMessage viewerLogin = await viewerClient.PostAsJsonAsync(
                new Uri("/test/auth/staff-login", UriKind.Relative),
                new LoginRequest { Email = viewerEmail, Password = StrongPassword });
            Assert.Equal(HttpStatusCode.OK, viewerLogin.StatusCode);

            // Viewer can search/view customer list and detail, and Staff users never appear in Customer directory
            HttpResponseMessage listResp = await viewerClient.GetAsync(new Uri("/admin/customers?Search=Rahim", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, listResp.StatusCode);
            string listHtml = await listResp.Content.ReadAsStringAsync();
            Assert.Contains("Rahim Uddin", listHtml, StringComparison.Ordinal);

            HttpResponseMessage staffSearchResp = await viewerClient.GetAsync(new Uri($"/admin/customers?Search={Uri.EscapeDataString(viewerEmail)}", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, staffSearchResp.StatusCode);
            string staffSearchHtml = await staffSearchResp.Content.ReadAsStringAsync();
            Assert.Contains("No customers found", staffSearchHtml, StringComparison.Ordinal);

            HttpResponseMessage detailResp = await viewerClient.GetAsync(new Uri($"/admin/customers/{customerId}", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, detailResp.StatusCode);
            string detailHtml = await detailResp.Content.ReadAsStringAsync();
            Assert.Contains(customerEmail, detailHtml, StringComparison.Ordinal);

            // Viewer MUST be denied (redirected to /access-denied) when attempting to disable a customer
            HttpResponseMessage forbiddenToggle = await PostFormAsync(
                viewerClient,
                "/admin/customers/toggle-status",
                ExtractAntiforgeryToken(detailHtml),
                new Dictionary<string, string>
                {
                    ["CustomerUserId"] = customerId.ToString(),
                    ["IsActive"] = "false"
                });
            Assert.Equal(HttpStatusCode.Redirect, forbiddenToggle.StatusCode);
            Assert.Contains("/access-denied", forbiddenToggle.Headers.Location?.ToString(), StringComparison.Ordinal);

            // 3. Owner disables the Customer -> session revoked immediately & Staff cannot be touched via Customer handler
            using HttpClient ownerClient = CreateBrowserClient(factory, "198.51.100.44");
            string ownerLoginHtml = await (await ownerClient.GetAsync(new Uri("/login", UriKind.Relative))).Content.ReadAsStringAsync();
            await PostFormAsync(
                ownerClient,
                "/login",
                ExtractAntiforgeryToken(ownerLoginHtml),
                new Dictionary<string, string>
                {
                    ["Input.Email"] = "owner@example.com",
                    ["Input.Password"] = StrongPassword
                });

            string ownerDetailHtml = await (await ownerClient.GetAsync(new Uri($"/admin/customers/{customerId}", UriKind.Relative))).Content.ReadAsStringAsync();
            HttpResponseMessage disableResp = await PostFormAsync(
                ownerClient,
                "/admin/customers/toggle-status",
                ExtractAntiforgeryToken(ownerDetailHtml),
                new Dictionary<string, string>
                {
                    ["CustomerUserId"] = customerId.ToString(),
                    ["IsActive"] = "false"
                });
            Assert.Equal(HttpStatusCode.Redirect, disableResp.StatusCode);

            // Wait > 5s so SecurityStampValidator checks DB stamp on next Customer request
            await Task.Delay(TimeSpan.FromSeconds(5.5));
            HttpResponseMessage revokedResp = await customerClient.GetAsync(new Uri("/account", UriKind.Relative));
            Assert.Equal(HttpStatusCode.Redirect, revokedResp.StatusCode);
            Assert.Contains("/login", revokedResp.Headers.Location?.ToString(), StringComparison.Ordinal);

            // Handler rejects targeting a Staff user and SortBy="created"/"last_login" returns newest first
            await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
            {
                ListCustomersHandler listCustomers = scope.ServiceProvider.GetRequiredService<ListCustomersHandler>();
                RegisterVisitorHandler reg = scope.ServiceProvider.GetRequiredService<RegisterVisitorHandler>();
                Result<Guid> secondCustRes = await reg.HandleAsync(new RegisterVisitorRequest
                {
                    FullName = "Karim Mia",
                    Email = $"cust2-{Guid.NewGuid():N}@example.com",
                    Password = StrongPassword
                });
                Assert.True(secondCustRes.IsSuccess);

                var createdSorted = await listCustomers.HandleAsync(new TavoSoft.Contracts.Common.PagedRequest { SortBy = "created" });
                Assert.True(createdSorted.IsSuccess);
                Assert.Equal(secondCustRes.Value, createdSorted.Value.Items[0].Id);

                var createdAsc = await listCustomers.HandleAsync(new TavoSoft.Contracts.Common.PagedRequest { SortBy = "created", SortDesc = true });
                Assert.True(createdAsc.IsSuccess);
                Assert.Equal(customerId, createdAsc.Value.Items[0].Id);

                var loginSorted = await listCustomers.HandleAsync(new TavoSoft.Contracts.Common.PagedRequest { SortBy = "last_login" });
                Assert.True(loginSorted.IsSuccess);
                Assert.Equal(customerId, loginSorted.Value.Items[0].Id);

                ToggleCustomerStatusHandler toggleHandler = scope.ServiceProvider.GetRequiredService<ToggleCustomerStatusHandler>();
                Result staffTargetRes = await toggleHandler.HandleAsync(
                    ownerId,
                    new ToggleCustomerStatusRequest { CustomerUserId = ownerId, IsActive = false });
                Assert.True(staffTargetRes.IsFailure);
                Assert.Equal("customers.not_found", staffTargetRes.Error!.Code);

                AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                Assert.True(await db.AuditLogs.AsNoTracking().AnyAsync(a => a.Action == "customer.disabled" && a.EntityId == customerId.ToString()));
            }
        }
        finally
        {
            await freshPostgres.DisposeAsync();
        }
    }

    [Fact]
    public async Task EmailOutbox_EncryptsRetriesScrubsDeadLetters_AndCleanupServicePurgesAgedRows()
    {
        RealPostgresFixture freshPostgres = new();
        await freshPostgres.InitializeAsync();

        try
        {
            await using AppTestFactory factory = new(freshPostgres.ConnectionString);
            _ = factory.Services;

            // 1. When SMTP fails, SubmitContactHandler still succeeds and persists an encrypted Pending outbox row
            factory.EmailSink.ThrowSmtpException = true;
            string recipient = $"outbox-{Guid.NewGuid():N}@example.com";

            await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
            {
                SubmitContactHandler contact = scope.ServiceProvider.GetRequiredService<SubmitContactHandler>();
                Result<Guid> res = await contact.HandleAsync(new SubmitContactRequest
                {
                    Name = "Outbox Tester",
                    Email = recipient,
                    Message = "Secret customer message body must be encrypted in outbox."
                });
                Assert.True(res.IsSuccess);
            }

            Guid outboxId;
            await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
            {
                AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                EmailOutboxItem row = await db.EmailOutbox.AsNoTracking().SingleAsync(x => x.ToEmail == recipient);
                outboxId = row.Id;

                Assert.Equal(EmailOutboxStatus.Pending, row.Status);
                Assert.Equal(1, row.AttemptCount);
                Assert.DoesNotContain("Outbox Tester", row.ProtectedBody, StringComparison.Ordinal);

                // Make it immediately due for retry
                await db.EmailOutbox
                    .Where(x => x.Id == outboxId)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.NextAttemptAtUtc, DateTimeOffset.UtcNow.AddSeconds(-5)));
            }

            // 2. Once SMTP recovers, ProcessDueBatchAsync delivers it, marks Sent, and scrubs encrypted payload
            factory.EmailSink.ThrowSmtpException = false;
            await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
            {
                IEmailOutbox outbox = scope.ServiceProvider.GetRequiredService<IEmailOutbox>();
                int processed = await outbox.ProcessDueBatchAsync();
                Assert.Equal(1, processed);

                AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                EmailOutboxItem sentRow = await db.EmailOutbox.AsNoTracking().SingleAsync(x => x.Id == outboxId);
                Assert.Equal(EmailOutboxStatus.Sent, sentRow.Status);
                Assert.Equal(string.Empty, sentRow.ProtectedBody);
                Assert.Null(sentRow.ProtectedHtmlBody);
                Assert.NotNull(sentRow.SentAtUtc);
            }

            Assert.Contains(factory.EmailSink.SentEmails, m => m.ToEmail == recipient);

            // 3. Exhausting MaxAttempts moves an item to DeadLetter
            factory.EmailSink.ThrowSmtpException = true;
            Guid dlqId;
            await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
            {
                IEmailOutbox outbox = scope.ServiceProvider.GetRequiredService<IEmailOutbox>();
                dlqId = await outbox.EnqueueAsync(new EmailMessage("dlq@example.com", "DLQ Test", "Body"));

                AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                await db.EmailOutbox
                    .Where(x => x.Id == dlqId)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(x => x.MaxAttempts, 1)
                        .SetProperty(x => x.NextAttemptAtUtc, DateTimeOffset.UtcNow.AddSeconds(-5)));

                int processed = await outbox.ProcessDueBatchAsync();
                Assert.Equal(0, processed);

                EmailOutboxItem dlqRow = await db.EmailOutbox.AsNoTracking().SingleAsync(x => x.Id == dlqId);
                Assert.Equal(EmailOutboxStatus.DeadLetter, dlqRow.Status);
                Assert.Equal(1, dlqRow.AttemptCount);
            }
            factory.EmailSink.ThrowSmtpException = false;

            // 3b. Active Sending lease is NOT claimed; stale Sending lease recovers cleanly on next ProcessDueBatchAsync
            string staleEmail = $"stale-{Guid.NewGuid():N}@example.com";
            await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
            {
                IEmailOutbox outbox = scope.ServiceProvider.GetRequiredService<IEmailOutbox>();
                Guid staleId = await outbox.EnqueueAsync(new EmailMessage(staleEmail, "Stale Lease Test", "Recover me"));

                AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                await db.EmailOutbox
                    .Where(x => x.Id == staleId)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(x => x.Status, EmailOutboxStatus.Sending)
                        .SetProperty(x => x.NextAttemptAtUtc, DateTimeOffset.UtcNow.AddMinutes(5)));

                int activeSkip = await outbox.ProcessDueBatchAsync();
                Assert.Equal(0, activeSkip);

                await db.EmailOutbox
                    .Where(x => x.Id == staleId)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(x => x.Status, EmailOutboxStatus.Sending)
                        .SetProperty(x => x.NextAttemptAtUtc, DateTimeOffset.UtcNow.AddMinutes(-10)));

                int recovered = await outbox.ProcessDueBatchAsync();
                Assert.Equal(1, recovered);

                EmailOutboxItem recoveredRow = await db.EmailOutbox.AsNoTracking().SingleAsync(x => x.Id == staleId);
                Assert.Equal(EmailOutboxStatus.Sent, recoveredRow.Status);
            }
            Assert.Contains(factory.EmailSink.SentEmails, m => m.ToEmail == staleEmail);

            // 3c. Cancellation during EnqueueAndTrySendAsync releases Sending back to Pending
            string cancelEmail = $"cancel-{Guid.NewGuid():N}@example.com";
            factory.EmailSink.SimulatedException = new OperationCanceledException("Client disconnected.");
            try
            {
                await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
                IEmailOutbox outbox = scope.ServiceProvider.GetRequiredService<IEmailOutbox>();
                EmailOutboxDispatchResult dispatch = await outbox.EnqueueAndTrySendAsync(new EmailMessage(cancelEmail, "Cancel Test", "Body"));
                Assert.False(dispatch.SentImmediately);

                AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                EmailOutboxItem row = await db.EmailOutbox.AsNoTracking().SingleAsync(x => x.Id == dispatch.OutboxId);
                Assert.Equal(EmailOutboxStatus.Pending, row.Status);
                Assert.Equal(0, row.AttemptCount);
            }
            finally
            {
                factory.EmailSink.SimulatedException = null;
            }

            // 4. MaintenanceCleanupService deletes aged Sent outbox rows and old ErrorLogs, while keeping DeadLetter & AuditLogs
            await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
            {
                AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                DateTimeOffset agedDate = DateTimeOffset.UtcNow.AddDays(-120);

                await db.EmailOutbox
                    .Where(x => x.Id == outboxId)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.SentAtUtc, agedDate));

                db.ErrorLogs.Add(new ErrorLog
                {
                    Id = Guid.CreateVersion7(),
                    OccurredAtUtc = agedDate,
                    RequestId = "old-err-req",
                    HttpMethod = "GET",
                    RequestPath = "/old",
                    ExceptionType = "InvalidOperationException",
                    Message = "Old error",
                    StatusCode = 500
                });
                await db.SaveChangesAsync();

                MaintenanceCleanupService cleanup = scope.ServiceProvider.GetRequiredService<MaintenanceCleanupService>();
                MaintenanceCleanupSummary summary = await cleanup.RunCleanupAsync();

                Assert.True(summary.DeletedOutboxItems >= 1);
                Assert.True(summary.DeletedErrorLogs >= 1);
                Assert.False(await db.EmailOutbox.AnyAsync(x => x.Id == outboxId));
                Assert.True(await db.EmailOutbox.AnyAsync(x => x.Id == dlqId));
            }
        }
        finally
        {
            await freshPostgres.DisposeAsync();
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
