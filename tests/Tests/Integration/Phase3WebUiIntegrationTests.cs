using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;
using TavoSoft.Tests.Infrastructure;
using Xunit;

namespace TavoSoft.Tests.Integration;

[Trait("Category", "PostgresIntegration")]
public sealed partial class Phase3WebUiIntegrationTests(RealPostgresFixture postgres) : IClassFixture<RealPostgresFixture>
{
    private const string StrongPassword1 = "T@voSoft!2026Alpha";
    private const string StrongPassword2 = "S#curePlate!8842";

    [GeneratedRegex(@"<input[^>]*name=""__RequestVerificationToken""[^>]*value=""([^""]+)""", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex AntiforgeryInputRegex();

    [Fact]
    public async Task StaticAssets_SecurityHeaders_CspNonce_HtmxConfig_And_MobileViewport_Work()
    {
        await using AppTestFactory factory = new(postgres);
        using HttpClient client = CreateBrowserClient(factory);

        foreach (string path in new[] { "/", "/login", "/register" })
        {
            HttpResponseMessage resp = await client.GetAsync(new Uri(path, UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);

            string html = await resp.Content.ReadAsStringAsync();
            Assert.DoesNotContain("/admin/login", html, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Staff Portal", html, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("viewport-fit=cover", html, StringComparison.Ordinal);
            Assert.Contains(@"content='{""allowEval"":false,""selfRequestsOnly"":true,""includeIndicatorStyles"":false}'", html, StringComparison.Ordinal);
            Assert.Contains(@"name=""csrf-token""", html, StringComparison.Ordinal);
            Assert.Contains("/css/app.css", html, StringComparison.Ordinal);
            Assert.Contains("/js/htmx.min.js", html, StringComparison.Ordinal);
            Assert.Contains("/js/app.js", html, StringComparison.Ordinal);
            Assert.Contains(@"id=""app-page-loader""", html, StringComparison.Ordinal);
            Assert.Contains("ts-wave-loader", html, StringComparison.Ordinal);
            Assert.DoesNotContain("ts-top-loader", html, StringComparison.Ordinal);
            Assert.DoesNotContain("ts-spinner", html, StringComparison.Ordinal);
            Assert.Contains("ts-toast-viewport", html, StringComparison.Ordinal);
            Assert.Contains(@"data-toast-template=""success""", html, StringComparison.Ordinal);

            string csp = resp.Headers.GetValues("Content-Security-Policy").Single();
            Assert.Contains("script-src 'self' 'nonce-", csp, StringComparison.Ordinal);
            Assert.Contains("style-src 'self'", csp, StringComparison.Ordinal);
            Assert.DoesNotContain("unsafe-inline", csp, StringComparison.Ordinal);
            Assert.DoesNotContain("unsafe-eval", csp, StringComparison.Ordinal);
        }

        foreach (string assetPath in new[] { "/css/app.css", "/js/htmx.min.js", "/js/app.js", "/manifest.webmanifest" })
        {
            HttpResponseMessage assetResp = await client.GetAsync(new Uri(assetPath, UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, assetResp.StatusCode);
            string body = await assetResp.Content.ReadAsStringAsync();
            Assert.False(string.IsNullOrWhiteSpace(body), $"Static asset '{assetPath}' returned empty body.");
        }
    }

    [Fact]
    public async Task SetupPage_BootstrapsOwnerOnce_ThenReturns404Forever()
    {
        RealPostgresFixture freshPostgres = new();
        await freshPostgres.InitializeAsync();
        try
        {
            await using AppTestFactory factory = new(freshPostgres);
            using HttpClient client = CreateBrowserClient(factory, allowAutoRedirect: false);

            HttpResponseMessage getSetup = await client.GetAsync(new Uri("/setup", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, getSetup.StatusCode);
            string setupHtml = await getSetup.Content.ReadAsStringAsync();
            string token = ExtractAntiforgeryToken(setupHtml);

            string ownerEmail = $"owner-{Guid.NewGuid():N}@example.com";
            HttpResponseMessage postSetup = await PostFormWithTokenAsync(
                client,
                "/setup",
                token,
                new Dictionary<string, string>
                {
                    ["Input.FullName"] = "Platform Founder",
                    ["Input.Email"] = ownerEmail,
                    ["Input.Password"] = StrongPassword1,
                    ["Input.ConfirmPassword"] = StrongPassword1
                });

            Assert.Equal(HttpStatusCode.Redirect, postSetup.StatusCode);
            Assert.Equal("/admin", postSetup.Headers.Location?.ToString());

            // Verify setup page permanently locks with 404 after bootstrap
            using HttpClient anonClient = CreateBrowserClient(factory, clientIp: "203.0.113.55", allowAutoRedirect: false);
            HttpResponseMessage secondGet = await anonClient.GetAsync(new Uri("/setup", UriKind.Relative));
            Assert.Equal(HttpStatusCode.NotFound, secondGet.StatusCode);
        }
        finally
        {
            await freshPostgres.DisposeAsync();
        }
    }

    [Fact]
    public async Task VisitorFlow_RegisterLoginProfilePasswordUpdateLogout_AndBlockedFromAdmin()
    {
        await using AppTestFactory factory = new(postgres);
        using HttpClient client = CreateBrowserClient(factory, clientIp: "198.51.100.21", allowAutoRedirect: false);

        string email = $"visitor-{Guid.NewGuid():N}@example.com";

        // 1. Register via /register
        HttpResponseMessage getReg = await client.GetAsync(new Uri("/register", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, getReg.StatusCode);
        string regHtml = await getReg.Content.ReadAsStringAsync();

        // Dual-side check: rendered HTML form carries client HTML5 constraints
        Assert.Contains("required", regHtml, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("minlength=\"10\"", regHtml, StringComparison.OrdinalIgnoreCase);

        HttpResponseMessage postReg = await PostFormWithTokenAsync(
            client,
            "/register",
            ExtractAntiforgeryToken(regHtml),
            new Dictionary<string, string>
            {
                ["Input.FullName"] = "Visitor One",
                ["Input.Email"] = email,
                ["Input.PhoneNumber"] = "+8801710025023",
                ["Input.Password"] = StrongPassword1,
                ["Input.ConfirmPassword"] = StrongPassword1
            });

        Assert.Equal(HttpStatusCode.Redirect, postReg.StatusCode);
        Assert.Equal("/login", postReg.Headers.Location?.ToString());

        // 2. Sign in via /login
        HttpResponseMessage getLogin = await client.GetAsync(new Uri("/login", UriKind.Relative));
        string loginHtml = await getLogin.Content.ReadAsStringAsync();
        HttpResponseMessage postLogin = await PostFormWithTokenAsync(
            client,
            "/login",
            ExtractAntiforgeryToken(loginHtml),
            new Dictionary<string, string>
            {
                ["Input.Email"] = email,
                ["Input.Password"] = StrongPassword1,
                ["Input.RememberMe"] = "false"
            });

        Assert.Equal(HttpStatusCode.Redirect, postLogin.StatusCode);
        Assert.Equal("/account", postLogin.Headers.Location?.ToString());

        // 3. Visitor cannot access /admin (redirected to /access-denied -> 403)
        HttpResponseMessage adminAttempt = await client.GetAsync(new Uri("/admin", UriKind.Relative));
        AssertForbiddenRedirect(adminAttempt);

        HttpResponseMessage deniedPage = await client.GetAsync(adminAttempt.Headers.Location!);
        Assert.Equal(HttpStatusCode.Forbidden, deniedPage.StatusCode);

        // 4. Update profile on /account
        HttpResponseMessage getAccount = await client.GetAsync(new Uri("/account", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, getAccount.StatusCode);
        string accountHtml = await getAccount.Content.ReadAsStringAsync();
        Assert.Contains(email, accountHtml, StringComparison.OrdinalIgnoreCase);

        HttpResponseMessage postProfile = await PostFormWithTokenAsync(
            client,
            "/account/profile",
            ExtractAntiforgeryToken(accountHtml),
            new Dictionary<string, string>
            {
                ["ProfileForm.FullName"] = "Visitor Updated",
                ["ProfileForm.PhoneNumber"] = "+8801700000001"
            });

        Assert.Equal(HttpStatusCode.Redirect, postProfile.StatusCode);

        HttpResponseMessage getAccountAfterProfile = await client.GetAsync(new Uri("/account", UriKind.Relative));
        string updatedAccountHtml = await getAccountAfterProfile.Content.ReadAsStringAsync();
        Assert.Contains("Visitor Updated", updatedAccountHtml, StringComparison.Ordinal);

        // 5. Wrong current password renders error inside the Change Password card (not Profile Details card)
        HttpResponseMessage wrongPwResp = await PostFormWithTokenAsync(
            client,
            "/account/password",
            ExtractAntiforgeryToken(updatedAccountHtml),
            new Dictionary<string, string>
            {
                ["PasswordForm.CurrentPassword"] = "WrongCurrent!999",
                ["PasswordForm.NewPassword"] = StrongPassword2,
                ["PasswordForm.ConfirmNewPassword"] = StrongPassword2
            });
        Assert.Equal(HttpStatusCode.OK, wrongPwResp.StatusCode);
        string wrongPwHtml = await wrongPwResp.Content.ReadAsStringAsync();
        Assert.Contains("Incorrect password", wrongPwHtml, StringComparison.OrdinalIgnoreCase);

        // 6. Change password on /account/password
        HttpResponseMessage postPassword = await PostFormWithTokenAsync(
            client,
            "/account/password",
            ExtractAntiforgeryToken(wrongPwHtml),
            new Dictionary<string, string>
            {
                ["PasswordForm.CurrentPassword"] = StrongPassword1,
                ["PasswordForm.NewPassword"] = StrongPassword2,
                ["PasswordForm.ConfirmNewPassword"] = StrongPassword2
            });

        Assert.Equal(HttpStatusCode.Redirect, postPassword.StatusCode);

        // Still signed in on current browser after RefreshSignInAsync
        HttpResponseMessage accountStillValid = await client.GetAsync(new Uri("/account", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, accountStillValid.StatusCode);

        // 6. Logout via POST /logout
        string latestHtml = await accountStillValid.Content.ReadAsStringAsync();
        HttpResponseMessage postLogout = await PostFormWithTokenAsync(
            client,
            "/logout",
            ExtractAntiforgeryToken(latestHtml),
            new Dictionary<string, string>());

        Assert.Equal(HttpStatusCode.Redirect, postLogout.StatusCode);

        //Account now redirects back to /login
        HttpResponseMessage afterLogout = await client.GetAsync(new Uri("/account", UriKind.Relative));
        Assert.Equal(HttpStatusCode.Redirect, afterLogout.StatusCode);
        Assert.StartsWith("/login", afterLogout.Headers.Location?.ToString(), StringComparison.OrdinalIgnoreCase);

        // 7. ForgotPassword -> extract single-use reset token -> ResetPassword -> login with new password
        using HttpClient resetClient = CreateBrowserClient(factory, clientIp: "198.51.100.22", allowAutoRedirect: false);
        string forgotHtml = await (await resetClient.GetAsync(new Uri("/forgot-password", UriKind.Relative))).Content.ReadAsStringAsync();
        HttpResponseMessage forgotPost = await PostFormWithTokenAsync(
            resetClient,
            "/forgot-password",
            ExtractAntiforgeryToken(forgotHtml),
            new Dictionary<string, string> { ["Input.Email"] = email });
        Assert.Equal(HttpStatusCode.OK, forgotPost.StatusCode);
        Assert.Contains("password reset instructions", await forgotPost.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);

        string resetToken = factory.EmailSink.ExtractTokenFromLatestEmail(email);
        string resetHtml = await (await resetClient.GetAsync(new Uri($"/reset-password?token={Uri.EscapeDataString(resetToken)}", UriKind.Relative))).Content.ReadAsStringAsync();
        const string StrongPassword3 = "R#setPlate!7731";
        HttpResponseMessage resetPost = await PostFormWithTokenAsync(
            resetClient,
            "/reset-password",
            ExtractAntiforgeryToken(resetHtml),
            new Dictionary<string, string>
            {
                ["Input.Token"] = resetToken,
                ["Input.NewPassword"] = StrongPassword3,
                ["Input.ConfirmPassword"] = StrongPassword3
            });
        Assert.Equal(HttpStatusCode.Redirect, resetPost.StatusCode);
        Assert.Equal("/login", resetPost.Headers.Location?.ToString());
    }

    [Fact]
    public async Task StaffOnboarding_DynamicPermissionGating_AndImmediateRevocationViaAdminUi()
    {
        RealPostgresFixture freshPostgres = new();
        await freshPostgres.InitializeAsync();
        try
        {
            await using AppTestFactory factory = new(freshPostgres);
            using HttpClient ownerClient = CreateBrowserClient(factory, clientIp: "198.51.100.31", allowAutoRedirect: false);
            using HttpClient staffClient = CreateBrowserClient(factory, clientIp: "198.51.100.32", allowAutoRedirect: false);

            // 1. Bootstrap Owner via /setup
            string ownerEmail = $"owner-{Guid.NewGuid():N}@example.com";
            HttpResponseMessage getSetup = await ownerClient.GetAsync(new Uri("/setup", UriKind.Relative));
            string setupHtml = await getSetup.Content.ReadAsStringAsync();
            await PostFormWithTokenAsync(
                ownerClient,
                "/setup",
                ExtractAntiforgeryToken(setupHtml),
                new Dictionary<string, string>
                {
                    ["Input.FullName"] = "Owner Admin",
                    ["Input.Email"] = ownerEmail,
                    ["Input.Password"] = StrongPassword1,
                    ["Input.ConfirmPassword"] = StrongPassword1
                });

            // 2. Owner creates a custom role 'StaffReader' with ONLY staff.view via /admin/roles/create
            HttpResponseMessage getCreateRole = await ownerClient.GetAsync(new Uri("/admin/roles/create", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, getCreateRole.StatusCode);
            string createRoleHtml = await getCreateRole.Content.ReadAsStringAsync();

            HttpResponseMessage postCreateRole = await PostFormWithTokenAsync(
                ownerClient,
                "/admin/roles/create",
                ExtractAntiforgeryToken(createRoleHtml),
                new Dictionary<string, string>
                {
                    ["Input.Name"] = "StaffReader",
                    ["Input.Description"] = "Read staff list only",
                    ["Input.PermissionCodes"] = "staff.view"
                });
            Assert.Equal(HttpStatusCode.Redirect, postCreateRole.StatusCode);

            Guid staffReaderRoleId;
            await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
            {
                AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                staffReaderRoleId = await db.Roles
                    .AsNoTracking()
                    .Where(r => r.Name == "StaffReader")
                    .Select(r => r.Id)
                    .SingleAsync();
            }

            // 3. Owner invites Staff via /admin/staff/invite assigned to StaffReader
            string staffEmail = $"staff-{Guid.NewGuid():N}@example.com";
            HttpResponseMessage getInvite = await ownerClient.GetAsync(new Uri("/admin/staff/invite", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, getInvite.StatusCode);
            string inviteHtml = await getInvite.Content.ReadAsStringAsync();

            HttpResponseMessage postInvite = await PostFormWithTokenAsync(
                ownerClient,
                "/admin/staff/invite",
                ExtractAntiforgeryToken(inviteHtml),
                new Dictionary<string, string>
                {
                    ["Input.FullName"] = "Invited Staff",
                    ["Input.Email"] = staffEmail,
                    ["Input.RoleIds"] = staffReaderRoleId.ToString()
                });
            Assert.Equal(HttpStatusCode.Redirect, postInvite.StatusCode);

            // Follow redirect to /admin/staff and verify standard success toast + single page-middle wave loader
            HttpResponseMessage staffAfterInvite = await ownerClient.GetAsync(new Uri("/admin/staff", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, staffAfterInvite.StatusCode);
            string staffAfterInviteHtml = await staffAfterInvite.Content.ReadAsStringAsync();
            Assert.Contains("ts-toast-success", staffAfterInviteHtml, StringComparison.Ordinal);
            Assert.Contains($"Invitation sent to {staffEmail}.", staffAfterInviteHtml, StringComparison.Ordinal);
            Assert.Contains(@"id=""app-page-loader""", staffAfterInviteHtml, StringComparison.Ordinal);
            Assert.Contains("ts-wave-loader", staffAfterInviteHtml, StringComparison.Ordinal);
            Assert.DoesNotContain("ts-top-loader", staffAfterInviteHtml, StringComparison.Ordinal);
            Assert.DoesNotContain("ts-spinner", staffAfterInviteHtml, StringComparison.Ordinal);

            string inviteToken = factory.EmailSink.ExtractTokenFromLatestEmail(staffEmail);

            // 4. Staff accepts invite via /staff/accept-invite and signs in via unified /login
            HttpResponseMessage getAccept = await staffClient.GetAsync(new Uri($"/staff/accept-invite?token={Uri.EscapeDataString(inviteToken)}", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, getAccept.StatusCode);
            string acceptHtml = await getAccept.Content.ReadAsStringAsync();

            HttpResponseMessage postAccept = await PostFormWithTokenAsync(
                staffClient,
                "/staff/accept-invite",
                ExtractAntiforgeryToken(acceptHtml),
                new Dictionary<string, string>
                {
                    ["Input.Token"] = inviteToken,
                    ["Input.Password"] = StrongPassword2,
                    ["Input.ConfirmPassword"] = StrongPassword2
                });
            Assert.Equal(HttpStatusCode.Redirect, postAccept.StatusCode);
            Assert.Equal("/login", postAccept.Headers.Location?.ToString());

            HttpResponseMessage getStaffLogin = await staffClient.GetAsync(new Uri("/login", UriKind.Relative));
            string staffLoginHtml = await getStaffLogin.Content.ReadAsStringAsync();
            HttpResponseMessage postStaffLogin = await PostFormWithTokenAsync(
                staffClient,
                "/login",
                ExtractAntiforgeryToken(staffLoginHtml),
                new Dictionary<string, string>
                {
                    ["Input.Email"] = staffEmail,
                    ["Input.Password"] = StrongPassword2
                });
            Assert.Equal(HttpStatusCode.Redirect, postStaffLogin.StatusCode);
            Assert.Equal("/admin", postStaffLogin.Headers.Location?.ToString());

            // 5. Staff CAN view /admin/staff (staff.view), CANNOT access invite, roles, audit, or logs
            Assert.Equal(HttpStatusCode.OK, (await staffClient.GetAsync(new Uri("/admin/staff", UriKind.Relative))).StatusCode);
            AssertForbiddenRedirect(await staffClient.GetAsync(new Uri("/admin/staff/invite", UriKind.Relative)));
            AssertForbiddenRedirect(await staffClient.GetAsync(new Uri("/admin/roles", UriKind.Relative)));
            AssertForbiddenRedirect(await staffClient.GetAsync(new Uri("/admin/audit", UriKind.Relative)));
            AssertForbiddenRedirect(await staffClient.GetAsync(new Uri("/admin/logs", UriKind.Relative)));

            // 6. Owner grants audit.view by editing StaffReader via /admin/roles/{id}/edit -> immediate effect!
            HttpResponseMessage getEditRole = await ownerClient.GetAsync(new Uri($"/admin/roles/{staffReaderRoleId}/edit", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, getEditRole.StatusCode);
            string editRoleHtml = await getEditRole.Content.ReadAsStringAsync();

            List<KeyValuePair<string, string>> addAuditForm =
            [
                new("__RequestVerificationToken", ExtractAntiforgeryToken(editRoleHtml)),
                new("Input.Name", "StaffReader"),
                new("Input.Description", "Staff and audit reader"),
                new("Input.PermissionCodes", "staff.view"),
                new("Input.PermissionCodes", "audit.view")
            ];
            HttpResponseMessage postAddAudit = await ownerClient.PostAsync(
                new Uri($"/admin/roles/{staffReaderRoleId}/edit", UriKind.Relative),
                new FormUrlEncodedContent(addAuditForm));
            Assert.Equal(HttpStatusCode.Redirect, postAddAudit.StatusCode);

            // Staff immediately accesses /admin/audit without re-login!
            Assert.Equal(HttpStatusCode.OK, (await staffClient.GetAsync(new Uri("/admin/audit", UriKind.Relative))).StatusCode);

            // 7. Owner revokes audit.view -> Staff is blocked immediately!
            HttpResponseMessage getEditRole2 = await ownerClient.GetAsync(new Uri($"/admin/roles/{staffReaderRoleId}/edit", UriKind.Relative));
            string editRoleHtml2 = await getEditRole2.Content.ReadAsStringAsync();
            HttpResponseMessage postRemoveAudit = await PostFormWithTokenAsync(
                ownerClient,
                $"/admin/roles/{staffReaderRoleId}/edit",
                ExtractAntiforgeryToken(editRoleHtml2),
                new Dictionary<string, string>
                {
                    ["Input.Name"] = "StaffReader",
                    ["Input.Description"] = "Staff reader only",
                    ["Input.PermissionCodes"] = "staff.view"
                });
            Assert.Equal(HttpStatusCode.Redirect, postRemoveAudit.StatusCode);

            AssertForbiddenRedirect(await staffClient.GetAsync(new Uri("/admin/audit", UriKind.Relative)));

            // 8. Non-htmx full-page /admin/staff/invite must NOT bind hx-post to #app-modal-body;
            // htmx GET /admin/staff/invite returns partial and htmx POST validates X-CSRF-TOKEN & emits HX-Trigger closeModal
            Assert.DoesNotContain(@"hx-target=""#app-modal-body""", inviteHtml, StringComparison.Ordinal);

            using HttpRequestMessage htmxGetInvite = new(HttpMethod.Get, "/admin/staff/invite");
            htmxGetInvite.Headers.Add("HX-Request", "true");
            HttpResponseMessage htmxGetInviteResp = await ownerClient.SendAsync(htmxGetInvite);
            Assert.Equal(HttpStatusCode.OK, htmxGetInviteResp.StatusCode);
            string htmxInvitePartial = await htmxGetInviteResp.Content.ReadAsStringAsync();
            Assert.Contains(@"hx-post=""/admin/staff/invite""", htmxInvitePartial, StringComparison.Ordinal);
            Assert.DoesNotContain("<!DOCTYPE html>", htmxInvitePartial, StringComparison.OrdinalIgnoreCase);

            // 9. Owner AssignRoles & ToggleStatus UI POST (disable staff revokes active cookie immediately)
            Guid staffUserId;
            Guid ownerRoleId;
            await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
            {
                AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                staffUserId = await db.Users.AsNoTracking().Where(u => u.Email == staffEmail).Select(u => u.Id).SingleAsync();
                ownerRoleId = await db.Roles.AsNoTracking().Where(r => r.IsSystem).Select(r => r.Id).SingleAsync();
            }

            // System Owner role edit is blocked cleanly
            HttpResponseMessage ownerRoleGet = await ownerClient.GetAsync(new Uri($"/admin/roles/{ownerRoleId}/edit", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, ownerRoleGet.StatusCode);
            string ownerRoleHtml = await ownerRoleGet.Content.ReadAsStringAsync();
            Assert.Contains("protected system role", ownerRoleHtml, StringComparison.OrdinalIgnoreCase);

            HttpResponseMessage assignGet = await ownerClient.GetAsync(new Uri($"/admin/staff/{staffUserId}/roles", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, assignGet.StatusCode);
            string assignHtml = await assignGet.Content.ReadAsStringAsync();
            HttpResponseMessage assignPost = await PostFormWithTokenAsync(
                ownerClient,
                $"/admin/staff/{staffUserId}/roles",
                ExtractAntiforgeryToken(assignHtml),
                new Dictionary<string, string>()); // Unassign all roles (rotates SecurityStamp)
            Assert.Equal(HttpStatusCode.Redirect, assignPost.StatusCode);

            // Role change rotates SecurityStamp -> existing cookie is immediately challenged to /login
            HttpResponseMessage afterRoleChange = await staffClient.GetAsync(new Uri("/admin/staff", UriKind.Relative));
            Assert.Equal(HttpStatusCode.Redirect, afterRoleChange.StatusCode);
            Assert.Contains("/login", afterRoleChange.Headers.Location?.ToString(), StringComparison.OrdinalIgnoreCase);

            // Re-authenticating Staff with zero roles allows /admin but blocks /admin/staff with AccessDenied
            using HttpClient staffClientReauthed = CreateBrowserClient(factory, clientIp: "198.51.100.33", allowAutoRedirect: false);
            string reauthHtml = await (await staffClientReauthed.GetAsync(new Uri("/login", UriKind.Relative))).Content.ReadAsStringAsync();
            await PostFormWithTokenAsync(
                staffClientReauthed,
                "/login",
                ExtractAntiforgeryToken(reauthHtml),
                new Dictionary<string, string>
                {
                    ["Input.Email"] = staffEmail,
                    ["Input.Password"] = StrongPassword2
                });
            AssertForbiddenRedirect(await staffClientReauthed.GetAsync(new Uri("/admin/staff", UriKind.Relative)));

            // Now delete empty custom role StaffReader via /admin/roles/delete
            HttpResponseMessage rolesListGet = await ownerClient.GetAsync(new Uri("/admin/roles", UriKind.Relative));
            string rolesListHtml = await rolesListGet.Content.ReadAsStringAsync();
            HttpResponseMessage deleteRolePost = await PostFormWithTokenAsync(
                ownerClient,
                "/admin/roles/delete",
                ExtractAntiforgeryToken(rolesListHtml),
                new Dictionary<string, string> { ["RoleId"] = staffReaderRoleId.ToString() });
            Assert.Equal(HttpStatusCode.Redirect, deleteRolePost.StatusCode);

            // Disable Staff via /admin/staff/toggle-status -> Staff session on staffClientReauthed is immediately revoked -> redirects to /login
            HttpResponseMessage staffListGet = await ownerClient.GetAsync(new Uri("/admin/staff", UriKind.Relative));
            string staffListHtml = await staffListGet.Content.ReadAsStringAsync();
            HttpResponseMessage disablePost = await PostFormWithTokenAsync(
                ownerClient,
                "/admin/staff/toggle-status",
                ExtractAntiforgeryToken(staffListHtml),
                new Dictionary<string, string>
                {
                    ["StaffUserId"] = staffUserId.ToString(),
                    ["IsActive"] = "false"
                });
            Assert.Equal(HttpStatusCode.Redirect, disablePost.StatusCode);

            HttpResponseMessage staffAfterDisable = await staffClientReauthed.GetAsync(new Uri("/admin", UriKind.Relative));
            Assert.Equal(HttpStatusCode.Redirect, staffAfterDisable.StatusCode);
            Assert.Contains("/login", staffAfterDisable.Headers.Location?.ToString(), StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            await freshPostgres.DisposeAsync();
        }
    }

    [Fact]
    public async Task AuditAndErrorLogUi_SearchByRequestId_AndPaginationWork()
    {
        RealPostgresFixture freshPostgres = new();
        await freshPostgres.InitializeAsync();
        try
        {
            await using AppTestFactory factory = new(freshPostgres);
            using HttpClient ownerClient = CreateBrowserClient(factory, clientIp: "198.51.100.41", allowAutoRedirect: false);

            // Bootstrap Owner
            HttpResponseMessage getSetup = await ownerClient.GetAsync(new Uri("/setup", UriKind.Relative));
            string setupHtml = await getSetup.Content.ReadAsStringAsync();
            await PostFormWithTokenAsync(
                ownerClient,
                "/setup",
                ExtractAntiforgeryToken(setupHtml),
                new Dictionary<string, string>
                {
                    ["Input.FullName"] = "Ops Owner",
                    ["Input.Email"] = $"ops-{Guid.NewGuid():N}@example.com",
                    ["Input.Password"] = StrongPassword1,
                    ["Input.ConfirmPassword"] = StrongPassword1
                });

            // Trigger unhandled exception on /test/boom and capture RequestId without leaking internal detail
            using HttpRequestMessage boomReq = new(HttpMethod.Get, "/test/boom");
            boomReq.Headers.Add("Accept", "application/json");
            HttpResponseMessage boomResp = await ownerClient.SendAsync(boomReq);
            Assert.Equal(HttpStatusCode.InternalServerError, boomResp.StatusCode);
            string boomJson = await boomResp.Content.ReadAsStringAsync();
            Assert.DoesNotContain("Sensitive internal database detail MUST NOT leak", boomJson, StringComparison.Ordinal);

            Match reqIdMatch = Regex.Match(boomJson, @"""requestId""\s*:\s*""([^""]+)""");
            Assert.True(reqIdMatch.Success);
            string requestId = reqIdMatch.Groups[1].Value;

            // Owner searches /admin/logs by RequestId
            HttpResponseMessage logsResp = await ownerClient.GetAsync(
                new Uri($"/admin/logs?RequestId={Uri.EscapeDataString(requestId)}", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, logsResp.StatusCode);
            string logsHtml = await logsResp.Content.ReadAsStringAsync();
            Assert.Contains(requestId, logsHtml, StringComparison.Ordinal);
            Assert.Contains("/test/boom", logsHtml, StringComparison.Ordinal);

            // Generate several audit events & test /admin/audit pagination
            HttpResponseMessage getCreateRole = await ownerClient.GetAsync(new Uri("/admin/roles/create", UriKind.Relative));
            string createHtml = await getCreateRole.Content.ReadAsStringAsync();
            await PostFormWithTokenAsync(
                ownerClient,
                "/admin/roles/create",
                ExtractAntiforgeryToken(createHtml),
                new Dictionary<string, string> { ["Input.Name"] = "AuditPageRole1" });

            HttpResponseMessage getCreateRole2 = await ownerClient.GetAsync(new Uri("/admin/roles/create", UriKind.Relative));
            string createHtml2 = await getCreateRole2.Content.ReadAsStringAsync();
            await PostFormWithTokenAsync(
                ownerClient,
                "/admin/roles/create",
                ExtractAntiforgeryToken(createHtml2),
                new Dictionary<string, string> { ["Input.Name"] = "AuditPageRole2" });

            HttpResponseMessage auditPage = await ownerClient.GetAsync(new Uri("/admin/audit?Page=1&PageSize=2", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, auditPage.StatusCode);
            string auditHtml = await auditPage.Content.ReadAsStringAsync();
            Assert.Contains("Showing", auditHtml, StringComparison.Ordinal);
            Assert.Contains("Next", auditHtml, StringComparison.Ordinal);

            // Page 2 binding works cleanly and out-of-range Page=999 still renders Back to Page 1 pagination
            HttpResponseMessage auditPage2 = await ownerClient.GetAsync(new Uri("/admin/audit?Page=2&PageSize=2", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, auditPage2.StatusCode);
            Assert.Contains("Previous", await auditPage2.Content.ReadAsStringAsync(), StringComparison.Ordinal);

            HttpResponseMessage auditPage999 = await ownerClient.GetAsync(new Uri("/admin/audit?Page=999&PageSize=2", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, auditPage999.StatusCode);
            Assert.Contains("Back to Page 1", await auditPage999.Content.ReadAsStringAsync(), StringComparison.Ordinal);

            // Invalid ClientIp via htmx filter swap renders validation error inside #audit-list-region
            using HttpRequestMessage invalidIpReq = new(HttpMethod.Get, "/admin/audit?ClientIp=not-an-ip");
            invalidIpReq.Headers.Add("HX-Request", "true");
            invalidIpReq.Headers.Add("HX-Target", "audit-list-region");
            HttpResponseMessage invalidIpResp = await ownerClient.SendAsync(invalidIpReq);
            Assert.Equal(HttpStatusCode.OK, invalidIpResp.StatusCode);
            Assert.Contains("valid IPv4 or IPv6", await invalidIpResp.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);

            // Inverted date ranges (FromDate > ToDate) are validated inside ListAuditLogsHandler / ListErrorLogsHandler
            HttpResponseMessage invertedAuditResp = await ownerClient.GetAsync(
                new Uri("/admin/audit?FromDate=2026-12-10&ToDate=2026-12-01", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, invertedAuditResp.StatusCode);
            Assert.Contains("From Date cannot be later than To Date", await invertedAuditResp.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);

            HttpResponseMessage invertedLogsResp = await ownerClient.GetAsync(
                new Uri("/admin/logs?FromDate=2026-12-10&ToDate=2026-12-01", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, invertedLogsResp.StatusCode);
            Assert.Contains("From Date cannot be later than To Date", await invertedLogsResp.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);

            // Oversized Action filter maps validation error inline to ActionFilter input
            string oversizedAction = new('a', 101);
            HttpResponseMessage oversizedActionResp = await ownerClient.GetAsync(
                new Uri($"/admin/audit?Action={oversizedAction}", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, oversizedActionResp.StatusCode);
            string oversizedActionHtml = await oversizedActionResp.Content.ReadAsStringAsync();
            Assert.Contains("data-valmsg-for=\"ActionFilter\"", oversizedActionHtml, StringComparison.Ordinal);
            Assert.Contains("Action filter cannot exceed 100 characters", oversizedActionHtml, StringComparison.Ordinal);

            // Inspect /admin/logs/{id} detail page & htmx partial
            Guid errorLogId;
            await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
            {
                AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                errorLogId = await db.ErrorLogs.AsNoTracking().Where(e => e.RequestId == requestId).Select(e => e.Id).SingleAsync();
            }

            HttpResponseMessage detailPage = await ownerClient.GetAsync(new Uri($"/admin/logs/{errorLogId}", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, detailPage.StatusCode);
            Assert.Contains(requestId, await detailPage.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }
        finally
        {
            await freshPostgres.DisposeAsync();
        }
    }

    [Fact]
    public async Task DualSideValidation_AntiforgeryEnforcement_OpenRedirectDefense_AndAuthRateLimit_Work()
    {
        await using AppTestFactory factory = new(postgres);
        using HttpClient client = CreateBrowserClient(factory, clientIp: "198.51.100.91", allowAutoRedirect: false);

        // 1. Missing Antiforgery token must return 400 Bad Request
        HttpResponseMessage missingCsrf = await client.PostAsync(
            new Uri("/register", UriKind.Relative),
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Input.FullName"] = "Bad CSRF",
                ["Input.Email"] = "badcsrf@example.com",
                ["Input.Password"] = StrongPassword1,
                ["Input.ConfirmPassword"] = StrongPassword1
            }));
        Assert.Equal(HttpStatusCode.BadRequest, missingCsrf.StatusCode);

        // 2. Server-side validation rejects invalid POST directly even if client HTML5 validation is bypassed
        HttpResponseMessage getReg = await client.GetAsync(new Uri("/register", UriKind.Relative));
        string regHtml = await getReg.Content.ReadAsStringAsync();
        string invalidEmail = $"shortpw-{Guid.NewGuid():N}@example.com";

        HttpResponseMessage invalidPost = await PostFormWithTokenAsync(
            client,
            "/register",
            ExtractAntiforgeryToken(regHtml),
            new Dictionary<string, string>
            {
                ["Input.FullName"] = "A",
                ["Input.Email"] = invalidEmail,
                ["Input.Password"] = "123",
                ["Input.ConfirmPassword"] = "123"
            });

        Assert.Equal(HttpStatusCode.OK, invalidPost.StatusCode);
        string invalidHtml = await invalidPost.Content.ReadAsStringAsync();
        Assert.Contains("between 2 and 150", invalidHtml, StringComparison.OrdinalIgnoreCase);

        await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
        {
            AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.False(await db.Users.AsNoTracking().AnyAsync(u => u.Email == invalidEmail));
        }

        // 3. Register valid visitor, then verify Open Redirect protection on /login
        using HttpClient visitorClient = CreateBrowserClient(factory, clientIp: "198.51.100.92", allowAutoRedirect: false);
        string visitorEmail = $"openredir-{Guid.NewGuid():N}@example.com";
        string vRegHtml = await (await visitorClient.GetAsync(new Uri("/register", UriKind.Relative))).Content.ReadAsStringAsync();
        await PostFormWithTokenAsync(
            visitorClient,
            "/register",
            ExtractAntiforgeryToken(vRegHtml),
            new Dictionary<string, string>
            {
                ["Input.FullName"] = "Redirect Guard",
                ["Input.Email"] = visitorEmail,
                ["Input.Password"] = StrongPassword1,
                ["Input.ConfirmPassword"] = StrongPassword1
            });

        string evilUrl = Uri.EscapeDataString("https://evil.example/phish");
        string loginHtml = await (await visitorClient.GetAsync(new Uri($"/login?returnUrl={evilUrl}", UriKind.Relative))).Content.ReadAsStringAsync();
        HttpResponseMessage postLogin = await PostFormWithTokenAsync(
            visitorClient,
            $"/login?returnUrl={evilUrl}",
            ExtractAntiforgeryToken(loginHtml),
            new Dictionary<string, string>
            {
                ["Input.Email"] = visitorEmail,
                ["Input.Password"] = StrongPassword1,
                ["ReturnUrl"] = "//evil.example/steal"
            });

        Assert.Equal(HttpStatusCode.Redirect, postLogin.StatusCode);
        Assert.Equal("/account", postLogin.Headers.Location?.ToString());

        // 4. Auth POST rate limiter trips on 4th attempt (AuthPermitLimit = 3 in AppTestFactory)
        using HttpClient bruteClient = CreateBrowserClient(factory, clientIp: "198.51.100.99", allowAutoRedirect: false);
        string bruteHtml = await (await bruteClient.GetAsync(new Uri("/login", UriKind.Relative))).Content.ReadAsStringAsync();
        string bruteCsrf = ExtractAntiforgeryToken(bruteHtml);

        for (int attempt = 0; attempt < 3; attempt++)
        {
            HttpResponseMessage attemptResp = await PostFormWithTokenAsync(
                bruteClient,
                "/login",
                bruteCsrf,
                new Dictionary<string, string>
                {
                    ["Input.Email"] = visitorEmail,
                    ["Input.Password"] = "WrongPassword!99"
                });
            Assert.NotEqual(HttpStatusCode.TooManyRequests, attemptResp.StatusCode);
        }

        HttpResponseMessage rateLimited = await PostFormWithTokenAsync(
            bruteClient,
            "/login",
            bruteCsrf,
            new Dictionary<string, string>
            {
                ["Input.Email"] = visitorEmail,
                ["Input.Password"] = "WrongPassword!99"
            });

        Assert.Equal(HttpStatusCode.TooManyRequests, rateLimited.StatusCode);
        Assert.True(rateLimited.Headers.Contains("Retry-After"));
    }

    [Fact]
    public async Task GlobalCsrf_RejectsMissingOrInvalidAntiforgeryTokens_AndMutatesNothing()
    {
        RealPostgresFixture freshPostgres = new();
        await freshPostgres.InitializeAsync();
        try
        {
            await using AppTestFactory factory = new(freshPostgres);
            using HttpClient ownerClient = CreateBrowserClient(factory, clientIp: "198.51.100.71", allowAutoRedirect: false);

            // Bootstrap Owner + create custom role + invite Staff
            string ownerEmail = $"csrf-owner-{Guid.NewGuid():N}@example.com";
            string setupHtml = await (await ownerClient.GetAsync(new Uri("/setup", UriKind.Relative))).Content.ReadAsStringAsync();
            await PostFormWithTokenAsync(
                ownerClient,
                "/setup",
                ExtractAntiforgeryToken(setupHtml),
                new Dictionary<string, string>
                {
                    ["Input.FullName"] = "CSRF Owner",
                    ["Input.Email"] = ownerEmail,
                    ["Input.Password"] = StrongPassword1,
                    ["Input.ConfirmPassword"] = StrongPassword1
                });

            string createRoleHtml = await (await ownerClient.GetAsync(new Uri("/admin/roles/create", UriKind.Relative))).Content.ReadAsStringAsync();
            await PostFormWithTokenAsync(
                ownerClient,
                "/admin/roles/create",
                ExtractAntiforgeryToken(createRoleHtml),
                new Dictionary<string, string> { ["Input.Name"] = "CsrfProtectedRole" });

            Guid roleId;
            await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
            {
                AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                roleId = await db.Roles.AsNoTracking().Where(r => r.Name == "CsrfProtectedRole").Select(r => r.Id).SingleAsync();
            }

            // 1. Anonymous POST to /login without CSRF token & with forged token -> 400 Bad Request
            using HttpClient anonClient = CreateBrowserClient(factory, clientIp: "198.51.100.72", allowAutoRedirect: false);
            HttpResponseMessage loginMissingToken = await anonClient.PostAsync(
                new Uri("/login", UriKind.Relative),
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["Input.Email"] = ownerEmail,
                    ["Input.Password"] = StrongPassword1
                }));
            Assert.Equal(HttpStatusCode.BadRequest, loginMissingToken.StatusCode);

            HttpResponseMessage loginForgedToken = await PostFormWithTokenAsync(
                anonClient,
                "/login",
                "forged-invalid-csrf-token",
                new Dictionary<string, string>
                {
                    ["Input.Email"] = ownerEmail,
                    ["Input.Password"] = StrongPassword1
                });
            Assert.Equal(HttpStatusCode.BadRequest, loginForgedToken.StatusCode);

            // 2. Authenticated POSTs without token or with forged token -> 400 Bad Request & zero DB mutation
            HttpResponseMessage profileMissingToken = await ownerClient.PostAsync(
                new Uri("/account/profile", UriKind.Relative),
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["ProfileForm.FullName"] = "Tampered Name"
                }));
            Assert.Equal(HttpStatusCode.BadRequest, profileMissingToken.StatusCode);

            HttpResponseMessage deleteMissingToken = await ownerClient.PostAsync(
                new Uri("/admin/roles/delete", UriKind.Relative),
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["RoleId"] = roleId.ToString()
                }));
            Assert.Equal(HttpStatusCode.BadRequest, deleteMissingToken.StatusCode);

            HttpResponseMessage toggleForgedToken = await PostFormWithTokenAsync(
                ownerClient,
                "/admin/staff/toggle-status",
                "forged-invalid-csrf-token",
                new Dictionary<string, string>
                {
                    ["StaffUserId"] = Guid.NewGuid().ToString(),
                    ["IsActive"] = "false"
                });
            Assert.Equal(HttpStatusCode.BadRequest, toggleForgedToken.StatusCode);

            await using (AsyncServiceScope verifyScope = factory.Services.CreateAsyncScope())
            {
                AppDbContext db = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
                Assert.True(await db.Roles.AsNoTracking().AnyAsync(r => r.Id == roleId));
                string storedName = await db.Users.AsNoTracking().Where(u => u.Email == ownerEmail).Select(u => u.FullName).SingleAsync();
                Assert.Equal("CSRF Owner", storedName);
            }
        }
        finally
        {
            await freshPostgres.DisposeAsync();
        }
    }

    [Fact]
    public async Task StaffEdit_UpdatesDetails_EnforcesValidation_AndWritesAuditLog()
    {
        RealPostgresFixture freshPostgres = new();
        await freshPostgres.InitializeAsync();
        try
        {
            await using AppTestFactory factory = new(freshPostgres);
            using HttpClient ownerClient = CreateBrowserClient(factory, clientIp: "198.51.100.75", allowAutoRedirect: false);

            string setupHtml = await (await ownerClient.GetAsync(new Uri("/setup", UriKind.Relative))).Content.ReadAsStringAsync();
            await PostFormWithTokenAsync(
                ownerClient,
                "/setup",
                ExtractAntiforgeryToken(setupHtml),
                new Dictionary<string, string>
                {
                    ["Input.FullName"] = "Staff Edit Owner",
                    ["Input.Email"] = "edit-owner@example.com",
                    ["Input.Password"] = StrongPassword1,
                    ["Input.ConfirmPassword"] = StrongPassword1
                });

            string inviteHtml = await (await ownerClient.GetAsync(new Uri("/admin/staff/invite", UriKind.Relative))).Content.ReadAsStringAsync();
            await PostFormWithTokenAsync(
                ownerClient,
                "/admin/staff/invite",
                ExtractAntiforgeryToken(inviteHtml),
                new Dictionary<string, string>
                {
                    ["Input.FullName"] = "Original Staff Name",
                    ["Input.Email"] = "staff-edit-target@example.com"
                });

            Guid staffId;
            await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
            {
                AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                staffId = await db.Users.AsNoTracking()
                    .Where(u => u.Email == "staff-edit-target@example.com")
                    .Select(u => u.Id)
                    .SingleAsync();
            }

            // 1. Staff list exposes Edit button/route for Owner
            string staffListHtml = await (await ownerClient.GetAsync(new Uri("/admin/staff", UriKind.Relative))).Content.ReadAsStringAsync();
            Assert.Contains($"/admin/staff/{staffId}/edit", staffListHtml, StringComparison.Ordinal);

            // 2. GET edit form renders existing details
            HttpResponseMessage getEditResp = await ownerClient.GetAsync(new Uri($"/admin/staff/{staffId}/edit", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, getEditResp.StatusCode);
            string editHtml = await getEditResp.Content.ReadAsStringAsync();
            Assert.Contains("Original Staff Name", editHtml, StringComparison.Ordinal);

            // 3. Invalid empty FullName is rejected
            HttpResponseMessage invalidPost = await PostFormWithTokenAsync(
                ownerClient,
                $"/admin/staff/{staffId}/edit",
                ExtractAntiforgeryToken(editHtml),
                new Dictionary<string, string>
                {
                    ["Input.FullName"] = " ",
                    ["Input.PhoneNumber"] = "+8801710025023"
                });
            Assert.Equal(HttpStatusCode.OK, invalidPost.StatusCode);
            Assert.Contains("Full name is required", await invalidPost.Content.ReadAsStringAsync(), StringComparison.Ordinal);

            // 4. Valid POST updates FullName + PhoneNumber and writes audit log
            HttpResponseMessage validPost = await PostFormWithTokenAsync(
                ownerClient,
                $"/admin/staff/{staffId}/edit",
                ExtractAntiforgeryToken(editHtml),
                new Dictionary<string, string>
                {
                    ["Input.FullName"] = "Updated Staff Name",
                    ["Input.PhoneNumber"] = "+8801710025023"
                });
            Assert.Equal(HttpStatusCode.Redirect, validPost.StatusCode);

            await using (AsyncServiceScope verifyScope = factory.Services.CreateAsyncScope())
            {
                AppDbContext db = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
                var updated = await db.Users.AsNoTracking()
                    .Where(u => u.Id == staffId)
                    .Select(u => new { u.FullName, u.PhoneNumber })
                    .SingleAsync();
                Assert.Equal("Updated Staff Name", updated.FullName);
                Assert.Equal("+8801710025023", updated.PhoneNumber);

                bool hasAudit = await db.AuditLogs.AsNoTracking()
                    .AnyAsync(a => a.Action == "staff.updated" && a.EntityId == staffId.ToString());
                Assert.True(hasAudit);
            }
        }
        finally
        {
            await freshPostgres.DisposeAsync();
        }
    }

    [Fact]
    public async Task StaffInviteUi_HidesRolesWithoutAssignRoles_AndBlocksPendingEnableInUiAndPost()
    {
        RealPostgresFixture freshPostgres = new();
        await freshPostgres.InitializeAsync();
        try
        {
            await using AppTestFactory factory = new(freshPostgres);
            using HttpClient ownerClient = CreateBrowserClient(factory, clientIp: "198.51.100.81", allowAutoRedirect: false);
            using HttpClient inviterClient = CreateBrowserClient(factory, clientIp: "198.51.100.82", allowAutoRedirect: false);

            // 1. Bootstrap Owner
            string setupHtml = await (await ownerClient.GetAsync(new Uri("/setup", UriKind.Relative))).Content.ReadAsStringAsync();
            await PostFormWithTokenAsync(
                ownerClient,
                "/setup",
                ExtractAntiforgeryToken(setupHtml),
                new Dictionary<string, string>
                {
                    ["Input.FullName"] = "UI Security Owner",
                    ["Input.Email"] = "ui-sec-owner@example.com",
                    ["Input.Password"] = StrongPassword1,
                    ["Input.ConfirmPassword"] = StrongPassword1
                });

            // 2. Owner creates a role with ONLY staff.view + staff.create (no staff.assign_roles)
            string createRoleHtml = await (await ownerClient.GetAsync(new Uri("/admin/roles/create", UriKind.Relative))).Content.ReadAsStringAsync();
            List<KeyValuePair<string, string>> inviterRoleForm =
            [
                new("__RequestVerificationToken", ExtractAntiforgeryToken(createRoleHtml)),
                new("Input.Name", "StaffInviterOnly"),
                new("Input.Description", "Can view and invite staff only"),
                new("Input.PermissionCodes", "staff.view"),
                new("Input.PermissionCodes", "staff.create")
            ];
            HttpResponseMessage createInviterRoleResp = await ownerClient.PostAsync(
                new Uri("/admin/roles/create", UriKind.Relative),
                new FormUrlEncodedContent(inviterRoleForm));
            Assert.Equal(HttpStatusCode.Redirect, createInviterRoleResp.StatusCode);

            // Also create a higher-privilege custom role to attempt tampering with
            string createRoleHtml2 = await (await ownerClient.GetAsync(new Uri("/admin/roles/create", UriKind.Relative))).Content.ReadAsStringAsync();
            List<KeyValuePair<string, string>> auditorRoleForm =
            [
                new("__RequestVerificationToken", ExtractAntiforgeryToken(createRoleHtml2)),
                new("Input.Name", "SecurityAuditor"),
                new("Input.Description", "Can view audit logs"),
                new("Input.PermissionCodes", "audit.view")
            ];
            HttpResponseMessage createAuditorRoleResp = await ownerClient.PostAsync(
                new Uri("/admin/roles/create", UriKind.Relative),
                new FormUrlEncodedContent(auditorRoleForm));
            Assert.Equal(HttpStatusCode.Redirect, createAuditorRoleResp.StatusCode);

            Guid inviterRoleId;
            Guid auditorRoleId;
            await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
            {
                AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                inviterRoleId = await db.Roles.AsNoTracking().Where(r => r.Name == "StaffInviterOnly").Select(r => r.Id).SingleAsync();
                auditorRoleId = await db.Roles.AsNoTracking().Where(r => r.Name == "SecurityAuditor").Select(r => r.Id).SingleAsync();
            }

            // 3. Owner invites the inviter-only staff member
            string inviterEmail = "inviter-ui@example.com";
            string ownerInviteHtml = await (await ownerClient.GetAsync(new Uri("/admin/staff/invite", UriKind.Relative))).Content.ReadAsStringAsync();
            Assert.Contains("name=\"Input.RoleIds\"", ownerInviteHtml, StringComparison.Ordinal);

            HttpResponseMessage inviteInviterResp = await PostFormWithTokenAsync(
                ownerClient,
                "/admin/staff/invite",
                ExtractAntiforgeryToken(ownerInviteHtml),
                new Dictionary<string, string>
                {
                    ["Input.FullName"] = "Limited Inviter",
                    ["Input.Email"] = inviterEmail,
                    ["Input.RoleIds"] = inviterRoleId.ToString()
                });
            Assert.Equal(HttpStatusCode.Redirect, inviteInviterResp.StatusCode);

            Guid pendingStaffId;
            await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
            {
                AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                pendingStaffId = await db.Users.AsNoTracking().Where(u => u.Email == inviterEmail).Select(u => u.Id).SingleAsync();
            }

            // 4. While inviter-only staff is still Pending Invite, /admin/staff MUST NOT show Enable button for them,
            //    and a raw POST /admin/staff/toggle-status (IsActive=true) MUST be rejected leaving IsActive == false.
            string staffListWhilePending = await (await ownerClient.GetAsync(new Uri("/admin/staff", UriKind.Relative))).Content.ReadAsStringAsync();
            Assert.Contains("Pending Invite", staffListWhilePending, StringComparison.Ordinal);
            Assert.DoesNotContain("/admin/staff/toggle-status", staffListWhilePending, StringComparison.Ordinal);

            HttpResponseMessage rawEnableResp = await PostFormWithTokenAsync(
                ownerClient,
                "/admin/staff/toggle-status",
                ExtractAntiforgeryToken(staffListWhilePending),
                new Dictionary<string, string>
                {
                    ["StaffUserId"] = pendingStaffId.ToString(),
                    ["IsActive"] = "true"
                });
            Assert.Equal(HttpStatusCode.Redirect, rawEnableResp.StatusCode);

            await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
            {
                AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                bool stillInactive = await db.Users.AsNoTracking()
                    .Where(u => u.Id == pendingStaffId)
                    .Select(u => !u.IsActive)
                    .SingleAsync();
                Assert.True(stillInactive);
            }

            // 5. Inviter-only staff accepts invite and signs in
            string inviteToken = factory.EmailSink.ExtractTokenFromLatestEmail(inviterEmail);
            string acceptHtml = await (await inviterClient.GetAsync(new Uri($"/staff/accept-invite?token={Uri.EscapeDataString(inviteToken)}", UriKind.Relative))).Content.ReadAsStringAsync();
            HttpResponseMessage acceptPost = await PostFormWithTokenAsync(
                inviterClient,
                "/staff/accept-invite",
                ExtractAntiforgeryToken(acceptHtml),
                new Dictionary<string, string>
                {
                    ["Input.Token"] = inviteToken,
                    ["Input.Password"] = StrongPassword2,
                    ["Input.ConfirmPassword"] = StrongPassword2
                });
            Assert.Equal(HttpStatusCode.Redirect, acceptPost.StatusCode);

            string loginHtml = await (await inviterClient.GetAsync(new Uri("/login", UriKind.Relative))).Content.ReadAsStringAsync();
            HttpResponseMessage loginPost = await PostFormWithTokenAsync(
                inviterClient,
                "/login",
                ExtractAntiforgeryToken(loginHtml),
                new Dictionary<string, string>
                {
                    ["Input.Email"] = inviterEmail,
                    ["Input.Password"] = StrongPassword2
                });
            Assert.Equal(HttpStatusCode.Redirect, loginPost.StatusCode);

            // 6. GET /admin/staff/invite for inviter-only staff MUST NOT render Input.RoleIds checkboxes or role names
            HttpResponseMessage inviterGetInvite = await inviterClient.GetAsync(new Uri("/admin/staff/invite", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, inviterGetInvite.StatusCode);
            string inviterInviteHtml = await inviterGetInvite.Content.ReadAsStringAsync();
            Assert.DoesNotContain("name=\"Input.RoleIds\"", inviterInviteHtml, StringComparison.Ordinal);
            Assert.DoesNotContain("SecurityAuditor", inviterInviteHtml, StringComparison.Ordinal);

            // 7. Tampered POST /admin/staff/invite with Input.RoleIds MUST be rejected without creating user,
            //    and the re-rendered form MUST still hide Input.RoleIds checkboxes.
            string tamperedEmail = "tampered-escalation@example.com";
            HttpResponseMessage tamperedPost = await PostFormWithTokenAsync(
                inviterClient,
                "/admin/staff/invite",
                ExtractAntiforgeryToken(inviterInviteHtml),
                new Dictionary<string, string>
                {
                    ["Input.FullName"] = "Tampered Escalation",
                    ["Input.Email"] = tamperedEmail,
                    ["Input.RoleIds"] = auditorRoleId.ToString()
                });
            Assert.Equal(HttpStatusCode.OK, tamperedPost.StatusCode);
            string tamperedHtml = await tamperedPost.Content.ReadAsStringAsync();
            Assert.Contains("do not have permission to assign roles", tamperedHtml, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("name=\"Input.RoleIds\"", tamperedHtml, StringComparison.Ordinal);

            await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
            {
                AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                Assert.False(await db.Users.AsNoTracking().AnyAsync(u => u.Email == tamperedEmail));
            }

            // 8. Valid POST /admin/staff/invite WITHOUT Input.RoleIds succeeds cleanly
            string validRolelessEmail = "valid-roleless-ui@example.com";
            HttpResponseMessage validPost = await PostFormWithTokenAsync(
                inviterClient,
                "/admin/staff/invite",
                ExtractAntiforgeryToken(tamperedHtml),
                new Dictionary<string, string>
                {
                    ["Input.FullName"] = "Roleless UI Staff",
                    ["Input.Email"] = validRolelessEmail
                });
            Assert.Equal(HttpStatusCode.Redirect, validPost.StatusCode);
        }
        finally
        {
            await freshPostgres.DisposeAsync();
        }
    }

    [Fact]
    public async Task ContactForm_HoneypotDropsBots_AndDedicatedRateLimitDoesNotBurnAuthBucket()
    {
        RealPostgresFixture freshPostgres = new();
        await freshPostgres.InitializeAsync();
        try
        {
            await using AppTestFactory factory = new(freshPostgres);
            const string sharedIp = "198.51.100.88";
            using HttpClient client = CreateBrowserClient(factory, clientIp: sharedIp, allowAutoRedirect: false);

            string contactHtml = await (await client.GetAsync(new Uri("/contact", UriKind.Relative))).Content.ReadAsStringAsync();
            string csrf = ExtractAntiforgeryToken(contactHtml);

            // 1. Bot filling honeypot Input.Website redirects cleanly without saving DB row or sending email
            string botEmail = "bot-honeypot@example.com";
            HttpResponseMessage botResp = await PostFormWithTokenAsync(
                client,
                "/contact",
                csrf,
                new Dictionary<string, string>
                {
                    ["Input.Name"] = "Spam Bot",
                    ["Input.Email"] = botEmail,
                    ["Input.Message"] = "Buy cheap spam links!",
                    ["Input.Website"] = "https://spam.invalid"
                });
            Assert.Equal(HttpStatusCode.Redirect, botResp.StatusCode);

            await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
            {
                AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                Assert.False(await db.ContactMessages.AsNoTracking().AnyAsync(c => c.Email == botEmail));
            }
            Assert.DoesNotContain(factory.EmailSink.SentEmails, m => string.Equals(m.ToEmail, botEmail, StringComparison.OrdinalIgnoreCase));

            // 2. Exhaust contact bucket (ContactPermitLimit = 5 in AppTestFactory; 1 used above, 4 more allowed, 6th -> 429)
            for (int i = 0; i < 4; i++)
            {
                HttpResponseMessage okResp = await PostFormWithTokenAsync(
                    client,
                    "/contact",
                    csrf,
                    new Dictionary<string, string>
                    {
                        ["Input.Name"] = $"Legit User {i}",
                        ["Input.Email"] = $"legit-{i}@example.com",
                        ["Input.Message"] = "Real inquiry message here."
                    });
                Assert.Equal(HttpStatusCode.Redirect, okResp.StatusCode);
            }

            HttpResponseMessage contactLimited = await PostFormWithTokenAsync(
                client,
                "/contact",
                csrf,
                new Dictionary<string, string>
                {
                    ["Input.Name"] = "Sixth User",
                    ["Input.Email"] = "sixth@example.com",
                    ["Input.Message"] = "Should hit contact rate limit."
                });
            Assert.Equal(HttpStatusCode.TooManyRequests, contactLimited.StatusCode);

            // 3. Same IP's /login auth bucket MUST remain unaffected (not 429)
            string loginHtml = await (await client.GetAsync(new Uri("/login", UriKind.Relative))).Content.ReadAsStringAsync();
            HttpResponseMessage loginAttempt = await PostFormWithTokenAsync(
                client,
                "/login",
                ExtractAntiforgeryToken(loginHtml),
                new Dictionary<string, string>
                {
                    ["Input.Email"] = "nobody@example.com",
                    ["Input.Password"] = "WrongPassword!99"
                });
            Assert.NotEqual(HttpStatusCode.TooManyRequests, loginAttempt.StatusCode);
        }
        finally
        {
            await freshPostgres.DisposeAsync();
        }
    }

    [Fact]
    public async Task SettingsLogoUpload_PreservesOldLogoAndDeletesOrphanOnConcurrencyFailure()
    {
        RealPostgresFixture freshPostgres = new();
        await freshPostgres.InitializeAsync();
        List<string> filesToCleanup = [];
        try
        {
            await using AppTestFactory factory = new(freshPostgres);
            using HttpClient ownerClient = CreateBrowserClient(factory, clientIp: "198.51.100.89", allowAutoRedirect: false);

            // 1. Bootstrap Owner
            string setupHtml = await (await ownerClient.GetAsync(new Uri("/setup", UriKind.Relative))).Content.ReadAsStringAsync();
            await PostFormWithTokenAsync(
                ownerClient,
                "/setup",
                ExtractAntiforgeryToken(setupHtml),
                new Dictionary<string, string>
                {
                    ["Input.FullName"] = "Settings Owner",
                    ["Input.Email"] = "settings-logo-owner@example.com",
                    ["Input.Password"] = StrongPassword1,
                    ["Input.ConfirmPassword"] = StrongPassword1
                });

            byte[] validPng = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D];

            // 2. First save with wide horizontal Logo #1 (400x100 PNG IHDR) succeeds as logo-wide-*
            byte[] widePng =
            [
                0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
                0x00, 0x00, 0x00, 0x0D, (byte)'I', (byte)'H', (byte)'D', (byte)'R',
                0x00, 0x00, 0x01, 0x90, // width = 400
                0x00, 0x00, 0x00, 0x64  // height = 100
            ];
            string settingsHtml1 = await (await ownerClient.GetAsync(new Uri("/admin/settings", UriKind.Relative))).Content.ReadAsStringAsync();
            using (MultipartFormDataContent form1 = new())
            {
                form1.Add(new StringContent(ExtractAntiforgeryToken(settingsHtml1)), "__RequestVerificationToken");
                form1.Add(new StringContent("TavoSoft Test"), "Input.BusinessName");
                form1.Add(new StringContent("Reliable Platform Tagline"), "Input.Tagline");
                form1.Add(new StringContent("+8801710025023"), "Input.WhatsAppNumber");
                form1.Add(new StringContent("support@example.com"), "Input.SupportEmail");
                form1.Add(new StringContent("0"), "Input.RowVersion");
                form1.Add(new ByteArrayContent(widePng), "Input.LogoFile", "logo1.png");

                HttpResponseMessage save1 = await ownerClient.PostAsync(new Uri("/admin/settings", UriKind.Relative), form1);
                Assert.Equal(HttpStatusCode.Redirect, save1.StatusCode);
            }

            string? logo1Path;
            uint rowVersion1;
            await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
            {
                AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var s = await db.SiteSettings.AsNoTracking().SingleAsync();
                logo1Path = s.LogoPath;
                rowVersion1 = s.RowVersion;
            }

            Assert.False(string.IsNullOrWhiteSpace(logo1Path));
            Assert.StartsWith("/uploads/branding/logo-wide-", logo1Path, StringComparison.Ordinal);

            string webRoot = Path.Combine(
                factory.Services.GetRequiredService<Microsoft.AspNetCore.Hosting.IWebHostEnvironment>().ContentRootPath,
                "wwwroot");
            string brandingDir = Path.Combine(webRoot, "uploads", "branding");
            string logo1DiskPath = Path.Combine(brandingDir, Path.GetFileName(logo1Path));
            filesToCleanup.Add(logo1DiskPath);
            Assert.True(File.Exists(logo1DiskPath), "Initial logo file must exist on disk.");

            // Verify runtime uploaded logo is served cleanly via /uploads/*
            HttpResponseMessage logoFetch = await ownerClient.GetAsync(new Uri(logo1Path, UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, logoFetch.StatusCode);

            // 3. Submit Logo #2 with a stale RowVersion (rowVersion1 + 999) -> concurrency failure!
            string[] filesBeforeConflict = Directory.GetFiles(brandingDir);
            string settingsHtml2 = await (await ownerClient.GetAsync(new Uri("/admin/settings", UriKind.Relative))).Content.ReadAsStringAsync();
            using (MultipartFormDataContent form2 = new())
            {
                form2.Add(new StringContent(ExtractAntiforgeryToken(settingsHtml2)), "__RequestVerificationToken");
                form2.Add(new StringContent("TavoSoft Conflict"), "Input.BusinessName");
                form2.Add(new StringContent("Conflicting Tagline"), "Input.Tagline");
                form2.Add(new StringContent("+8801710025023"), "Input.WhatsAppNumber");
                form2.Add(new StringContent("support@example.com"), "Input.SupportEmail");
                form2.Add(new StringContent(logo1Path), "Input.LogoPath");
                form2.Add(new StringContent((rowVersion1 + 999).ToString(System.Globalization.CultureInfo.InvariantCulture)), "Input.RowVersion");
                form2.Add(new ByteArrayContent(validPng), "Input.LogoFile", "logo2.png");

                HttpResponseMessage conflictResp = await ownerClient.PostAsync(new Uri("/admin/settings", UriKind.Relative), form2);
                Assert.Equal(HttpStatusCode.OK, conflictResp.StatusCode);
                string conflictHtml = await conflictResp.Content.ReadAsStringAsync();
                Assert.Contains("modified by another user", conflictHtml, StringComparison.OrdinalIgnoreCase);
                Assert.Contains(logo1Path, conflictHtml, StringComparison.Ordinal);
            }

            // Old logo #1 MUST still exist on disk, and NO orphan logo #2 file may remain in brandingDir
            Assert.True(File.Exists(logo1DiskPath), "Original logo must NOT be deleted when DB commit fails.");
            string[] filesAfterConflict = Directory.GetFiles(brandingDir);
            Assert.Equal(filesBeforeConflict.Length, filesAfterConflict.Length);

            // 4. Uploaded logo renders across public header, auth cards, admin desktop sidebar (full+compact), and mobile drawer
            using HttpClient anonClient = CreateBrowserClient(factory, clientIp: "198.51.100.90", allowAutoRedirect: false);

            string homeHtml = await (await anonClient.GetAsync(new Uri("/", UriKind.Relative))).Content.ReadAsStringAsync();
            Assert.Contains(logo1Path, homeHtml, StringComparison.Ordinal);

            string loginHtml = await (await anonClient.GetAsync(new Uri("/login", UriKind.Relative))).Content.ReadAsStringAsync();
            Assert.Contains(logo1Path, loginHtml, StringComparison.Ordinal);

            string registerHtml = await (await anonClient.GetAsync(new Uri("/register", UriKind.Relative))).Content.ReadAsStringAsync();
            Assert.Contains(logo1Path, registerHtml, StringComparison.Ordinal);

            string adminHtml = await (await ownerClient.GetAsync(new Uri("/admin", UriKind.Relative))).Content.ReadAsStringAsync();
            Assert.Contains(logo1Path, adminHtml, StringComparison.Ordinal);
            Assert.Contains("ts-sidebar-logo-full", adminHtml, StringComparison.Ordinal);
            Assert.Contains("ts-sidebar-logo-compact", adminHtml, StringComparison.Ordinal);

            // 5. Remove Logo clears DB LogoPath, deletes file from disk, writes audit log, and reverts UI to monogram fallback
            string settingsBeforeRemoveHtml = await (await ownerClient.GetAsync(new Uri("/admin/settings", UriKind.Relative))).Content.ReadAsStringAsync();
            Assert.Contains("/admin/settings/remove-logo", settingsBeforeRemoveHtml, StringComparison.Ordinal);

            HttpResponseMessage removeResp = await PostFormWithTokenAsync(
                ownerClient,
                "/admin/settings/remove-logo",
                ExtractAntiforgeryToken(settingsBeforeRemoveHtml),
                new Dictionary<string, string>
                {
                    ["rowVersion"] = rowVersion1.ToString(System.Globalization.CultureInfo.InvariantCulture)
                });
            Assert.Equal(HttpStatusCode.Redirect, removeResp.StatusCode);
            Assert.Equal("/admin/settings", removeResp.Headers.Location?.ToString());

            Assert.False(File.Exists(logo1DiskPath), "Removed logo file must be deleted from disk.");

            await using (AsyncServiceScope verifyScope = factory.Services.CreateAsyncScope())
            {
                AppDbContext db = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
                string? storedLogoPath = await db.SiteSettings.AsNoTracking().Select(s => s.LogoPath).SingleAsync();
                Assert.Null(storedLogoPath);

                bool hasRemoveAudit = await db.AuditLogs.AsNoTracking()
                    .AnyAsync(a => a.Action == "settings.logo_removed");
                Assert.True(hasRemoveAudit);
            }

            string loginAfterRemoveHtml = await (await anonClient.GetAsync(new Uri("/login", UriKind.Relative))).Content.ReadAsStringAsync();
            Assert.DoesNotContain(logo1Path, loginAfterRemoveHtml, StringComparison.Ordinal);

            // 6. Uploading a square PNG (200x200) classifies as logo-icon-* and displays BusinessName alongside the icon
            byte[] squarePng =
            [
                0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
                0x00, 0x00, 0x00, 0x0D, (byte)'I', (byte)'H', (byte)'D', (byte)'R',
                0x00, 0x00, 0x00, 0xC8, // width = 200
                0x00, 0x00, 0x00, 0xC8  // height = 200
            ];
            uint rowVersionAfterRemove;
            await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
            {
                AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                rowVersionAfterRemove = await db.SiteSettings.AsNoTracking().Select(s => s.RowVersion).SingleAsync();
            }

            string settingsForSquareHtml = await (await ownerClient.GetAsync(new Uri("/admin/settings", UriKind.Relative))).Content.ReadAsStringAsync();
            using (MultipartFormDataContent squareForm = new())
            {
                squareForm.Add(new StringContent(ExtractAntiforgeryToken(settingsForSquareHtml)), "__RequestVerificationToken");
                squareForm.Add(new StringContent("TavoSoft Test"), "Input.BusinessName");
                squareForm.Add(new StringContent("Reliable Platform Tagline"), "Input.Tagline");
                squareForm.Add(new StringContent("+8801710025023"), "Input.WhatsAppNumber");
                squareForm.Add(new StringContent("support@example.com"), "Input.SupportEmail");
                squareForm.Add(new StringContent(rowVersionAfterRemove.ToString(System.Globalization.CultureInfo.InvariantCulture)), "Input.RowVersion");
                squareForm.Add(new ByteArrayContent(squarePng), "Input.LogoFile", "square.png");

                HttpResponseMessage squareSave = await ownerClient.PostAsync(new Uri("/admin/settings", UriKind.Relative), squareForm);
                Assert.Equal(HttpStatusCode.Redirect, squareSave.StatusCode);
            }

            string? squareLogoPath;
            await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
            {
                AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                squareLogoPath = await db.SiteSettings.AsNoTracking().Select(s => s.LogoPath).SingleAsync();
            }

            Assert.False(string.IsNullOrWhiteSpace(squareLogoPath));
            Assert.StartsWith("/uploads/branding/logo-icon-", squareLogoPath, StringComparison.Ordinal);
            filesToCleanup.Add(Path.Combine(brandingDir, Path.GetFileName(squareLogoPath)));

            string settingsWithSquareHtml = await (await ownerClient.GetAsync(new Uri("/admin/settings", UriKind.Relative))).Content.ReadAsStringAsync();
            Assert.Contains("Square icon", settingsWithSquareHtml, StringComparison.Ordinal);
            Assert.Contains(squareLogoPath, settingsWithSquareHtml, StringComparison.Ordinal);
        }
        finally
        {
            foreach (string path in filesToCleanup)
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }

            await freshPostgres.DisposeAsync();
        }
    }

    private static HttpClient CreateBrowserClient(
        AppTestFactory factory,
        string clientIp = "203.0.113.10",
        bool allowAutoRedirect = true)
    {
        HttpClient client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = allowAutoRedirect,
            HandleCookies = true
        });
        client.DefaultRequestHeaders.Add(AppTestFactory.TestRemoteIpHeader, clientIp);
        return client;
    }

    private static string ExtractAntiforgeryToken(string html)
    {
        Match match = AntiforgeryInputRegex().Match(html);
        Assert.True(match.Success, "Could not locate __RequestVerificationToken hidden field in rendered HTML.");
        return match.Groups[1].Value;
    }

    private static async Task<HttpResponseMessage> PostFormWithTokenAsync(
        HttpClient client,
        string url,
        string antiforgeryToken,
        Dictionary<string, string> fields)
    {
        List<KeyValuePair<string, string>> payload =
        [
            new("__RequestVerificationToken", antiforgeryToken)
        ];
        foreach (KeyValuePair<string, string> kvp in fields)
        {
            payload.Add(new KeyValuePair<string, string>(kvp.Key, kvp.Value));
        }

        return await client.PostAsync(new Uri(url, UriKind.Relative), new FormUrlEncodedContent(payload));
    }

    private static void AssertForbiddenRedirect(HttpResponseMessage response)
    {
        if (response.StatusCode == HttpStatusCode.Forbidden)
        {
            return;
        }

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Uri? location = response.Headers.Location;
        Assert.NotNull(location);
        string path = location.IsAbsoluteUri ? location.AbsolutePath : location.OriginalString;
        Assert.StartsWith("/access-denied", path, StringComparison.OrdinalIgnoreCase);
    }
}
