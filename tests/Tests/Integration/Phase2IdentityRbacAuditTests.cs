using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Common.Security;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;
using TavoSoft.App.Features.Audit;
using TavoSoft.App.Features.Auth;
using TavoSoft.App.Features.Roles;
using TavoSoft.App.Features.Staff;
using TavoSoft.Contracts.Common;
using TavoSoft.Contracts.Features.Audit;
using TavoSoft.Contracts.Features.Auth;
using TavoSoft.Contracts.Features.Roles;
using TavoSoft.Contracts.Features.Staff;
using TavoSoft.Tests.Infrastructure;
using Xunit;

namespace TavoSoft.Tests.Integration;

[Trait("Category", "PostgresIntegration")]
public sealed class Phase2IdentityRbacAuditTests(RealPostgresFixture postgres) : IClassFixture<RealPostgresFixture>
{
    private const string StrongPassword1 = "M@pleRidge!942";
    private const string StrongPassword2 = "C#darValley!815";

    [Fact]
    public async Task OwnerBootstrap_SucceedsOnce_AndPermanentlyLocksAfterward()
    {
        RealPostgresFixture freshPostgres = new();
        await freshPostgres.InitializeAsync();
        try
        {
            await using AppTestFactory factory = new(freshPostgres);
            await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
            BootstrapOwnerHandler handler = scope.ServiceProvider.GetRequiredService<BootstrapOwnerHandler>();

            string email = $"owner-{Guid.NewGuid():N}@example.com";
            Result<Guid> first = await handler.HandleAsync(new BootstrapOwnerRequest
            {
                FullName = "System Owner",
                Email = email,
                Password = StrongPassword1
            });

            Assert.True(first.IsSuccess);

            Result<Guid> second = await handler.HandleAsync(new BootstrapOwnerRequest
            {
                FullName = "Another Owner",
                Email = $"owner2-{Guid.NewGuid():N}@example.com",
                Password = StrongPassword2
            });

            Assert.True(second.IsFailure);
            Assert.Equal(ErrorKind.Conflict, second.Error?.Kind);
        }
        finally
        {
            await freshPostgres.DisposeAsync();
        }
    }

    [Fact]
    public async Task VisitorRegistration_CreatesCustomer_WithZeroRoles_RejectedByStaffLogin_AndPostgresTriggerBlocksRoleInsert()
    {
        await using AppTestFactory factory = new(postgres);
        Guid ownerId = await EnsureOwnerBootstrappedAsync(factory);
        using HttpClient client = factory.CreateClient();

        string email = $"visitor-{Guid.NewGuid():N}@example.com";

        Guid customerId;
        await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
        {
            RegisterVisitorHandler reg = scope.ServiceProvider.GetRequiredService<RegisterVisitorHandler>();
            Result<Guid> regResult = await reg.HandleAsync(new RegisterVisitorRequest
            {
                FullName = "Visitor One",
                Email = email,
                Password = StrongPassword1
            });

            Assert.True(regResult.IsSuccess);
            customerId = regResult.Value;

            // UpdateStaffRolesHandler must refuse to assign roles to a Customer
            AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Guid ownerRoleId = await db.Roles.AsNoTracking().Where(r => r.IsSystem).Select(r => r.Id).FirstAsync();

            UpdateStaffRolesHandler updateRoles = scope.ServiceProvider.GetRequiredService<UpdateStaffRolesHandler>();
            Result roleReject = await updateRoles.HandleAsync(
                ownerId,
                new UpdateStaffRolesRequest
                {
                    StaffUserId = customerId,
                    RoleIds = [ownerRoleId]
                });

            Assert.True(roleReject.IsFailure);
            Assert.Equal(ErrorKind.Forbidden, roleReject.Error?.Kind);

            // Direct SQL bypass attempt MUST ALSO fail via PostgreSQL trigger trg_enforce_staff_only_roles
            PostgresException pgEx = await Assert.ThrowsAsync<PostgresException>(() =>
                db.Database.ExecuteSqlInterpolatedAsync(
                    $"INSERT INTO user_roles (user_id, role_id) VALUES ({customerId}, {ownerRoleId})"));
            Assert.Equal("23514", pgEx.SqlState);
        }

        // Customer login succeeds via customer endpoint, fails generically via staff endpoint
        HttpResponseMessage customerLogin = await client.PostAsJsonAsync(
            "/test/auth/customer-login",
            new LoginRequest { Email = email, Password = StrongPassword1 });
        Assert.Equal(HttpStatusCode.OK, customerLogin.StatusCode);

        HttpResponseMessage staffLogin = await client.PostAsJsonAsync(
            "/test/auth/staff-login",
            new LoginRequest { Email = email, Password = StrongPassword1 });
        Assert.Equal(HttpStatusCode.Unauthorized, staffLogin.StatusCode);

        // Customer cookie cannot access Staff permission endpoint (403 Forbidden)
        HttpResponseMessage permCheck = await client.GetAsync(new Uri("/test/perm/staff-view", UriKind.Relative));
        Assert.Equal(HttpStatusCode.Forbidden, permCheck.StatusCode);
    }

    [Fact]
    public async Task StaffInvite_TokenWorksOnceOnly_RejectsExpiredTamperedReused_AndActivatesOnAccept()
    {
        await using AppTestFactory factory = new(postgres);
        Guid ownerId = await EnsureOwnerBootstrappedAsync(factory);

        string staffEmail = $"staff-{Guid.NewGuid():N}@example.com";

        await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
        {
            InviteStaffHandler inviteHandler = scope.ServiceProvider.GetRequiredService<InviteStaffHandler>();
            Result<StaffInviteResultDto> inviteRes = await inviteHandler.HandleAsync(
                ownerId,
                new InviteStaffRequest
                {
                    FullName = "Invited Staff",
                    Email = staffEmail
                });

            Assert.True(inviteRes.IsSuccess);
            StaffInviteResultDto invite = inviteRes.Value;
            string inviteToken = factory.EmailSink.ExtractTokenFromLatestEmail(staffEmail);

            // Staff cannot log in before accepting invite
            AuthenticateUserHandler authHandler = scope.ServiceProvider.GetRequiredService<AuthenticateUserHandler>();
            Result<AuthenticatedUserDto> preAccept = await authHandler.HandleAsync(
                new LoginRequest { Email = staffEmail, Password = StrongPassword1 },
                UserType.Staff);
            Assert.True(preAccept.IsFailure);

            // Tampered token fails
            AcceptStaffInviteHandler acceptHandler = scope.ServiceProvider.GetRequiredService<AcceptStaffInviteHandler>();
            Result<Guid> tampered = await acceptHandler.HandleAsync(new AcceptStaffInviteRequest
            {
                Token = inviteToken[..^2] + "ZZ",
                Password = StrongPassword1
            });
            Assert.True(tampered.IsFailure);

            // Accept with real token succeeds
            Result<Guid> accepted = await acceptHandler.HandleAsync(new AcceptStaffInviteRequest
            {
                Token = inviteToken,
                Password = StrongPassword1
            });
            Assert.True(accepted.IsSuccess);

            // Reuse of same invite token MUST fail
            Result<Guid> reused = await acceptHandler.HandleAsync(new AcceptStaffInviteRequest
            {
                Token = inviteToken,
                Password = StrongPassword2
            });
            Assert.True(reused.IsFailure);

            // Expired token test
            AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            (string rawExpired, string expiredHash) = ActionTokenCrypto.GenerateTokenPair();
            db.UserActionTokens.Add(new UserActionToken
            {
                Id = Guid.CreateVersion7(),
                UserId = invite.UserId,
                Purpose = TokenPurpose.StaffInvite,
                TokenHash = expiredHash,
                ExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(-5),
                CreatedAtUtc = DateTimeOffset.UtcNow.AddHours(-25)
            });
            await db.SaveChangesAsync();

            Result<Guid> expired = await acceptHandler.HandleAsync(new AcceptStaffInviteRequest
            {
                Token = rawExpired,
                Password = StrongPassword2
            });
            Assert.True(expired.IsFailure);
        }
    }

    [Fact]
    public async Task LoginLockout_GenericErrors_AndResetPasswordSingleUse_RevokeSessionsAndAuditEvents()
    {
        await using AppTestFactory factory = new(postgres);
        using HttpClient client = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            HandleCookies = true
        });

        string email = $"resetuser-{Guid.NewGuid():N}@example.com";
        Guid userId;

        await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
        {
            RegisterVisitorHandler reg = scope.ServiceProvider.GetRequiredService<RegisterVisitorHandler>();
            Result<Guid> regRes = await reg.HandleAsync(new RegisterVisitorRequest
            {
                FullName = "Reset Test User",
                Email = email,
                Password = StrongPassword1
            });
            Assert.True(regRes.IsSuccess);
            userId = regRes.Value;

            // Unknown email vs wrong password return identical generic message
            AuthenticateUserHandler auth = scope.ServiceProvider.GetRequiredService<AuthenticateUserHandler>();
            Result<AuthenticatedUserDto> unknownRes = await auth.HandleAsync(
                new LoginRequest { Email = "nobody-here@example.com", Password = StrongPassword1 },
                UserType.Customer);
            Result<AuthenticatedUserDto> wrongPwRes = await auth.HandleAsync(
                new LoginRequest { Email = email, Password = "WrongPassword99!" },
                UserType.Customer);

            Assert.Equal(unknownRes.Error?.Message, wrongPwRes.Error?.Message);

            // Lockout after 4 more wrong attempts (5 total)
            for (int i = 0; i < 4; i++)
            {
                _ = await auth.HandleAsync(new LoginRequest { Email = email, Password = "WrongPassword99!" }, UserType.Customer);
            }

            // Even the right password must be rejected during lockout
            Result<AuthenticatedUserDto> duringLockout = await auth.HandleAsync(
                new LoginRequest { Email = email, Password = StrongPassword1 },
                UserType.Customer);
            Assert.True(duringLockout.IsFailure);

            // Reset lockout for cookie + password reset test
            UserManager<AppUser> userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            AppUser user = (await userManager.FindByIdAsync(userId.ToString()))!;
            await userManager.SetLockoutEndDateAsync(user, null);
            await userManager.ResetAccessFailedCountAsync(user);
        }

        // Sign in via HTTP cookie and confirm /test/protected works
        HttpResponseMessage loginResp = await client.PostAsJsonAsync(
            "/test/auth/customer-login",
            new LoginRequest { Email = email, Password = StrongPassword1 });
        Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);

        HttpResponseMessage protectedBefore = await client.GetAsync(new Uri("/test/protected", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, protectedBefore.StatusCode);

        // Forgot + Reset password rotates SecurityStamp and revokes existing cookie session immediately
        await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
        {
            ForgotPasswordHandler forgot = scope.ServiceProvider.GetRequiredService<ForgotPasswordHandler>();
            Result forgotUnknown = await forgot.HandleAsync(new ForgotPasswordRequest { Email = "unknown@example.com" });
            Assert.True(forgotUnknown.IsSuccess);
            Assert.DoesNotContain(factory.EmailSink.SentEmails, m => string.Equals(m.ToEmail, "unknown@example.com", StringComparison.OrdinalIgnoreCase));

            Result forgotKnown = await forgot.HandleAsync(new ForgotPasswordRequest { Email = email });
            Assert.True(forgotKnown.IsSuccess);
            string resetToken = factory.EmailSink.ExtractTokenFromLatestEmail(email);

            ResetPasswordHandler reset = scope.ServiceProvider.GetRequiredService<ResetPasswordHandler>();
            Result resetRes = await reset.HandleAsync(new ResetPasswordRequest
            {
                Token = resetToken,
                NewPassword = StrongPassword2
            });
            Assert.True(resetRes.IsSuccess);

            // Reuse MUST fail
            Result reuseRes = await reset.HandleAsync(new ResetPasswordRequest
            {
                Token = resetToken,
                NewPassword = StrongPassword1
            });
            Assert.True(reuseRes.IsFailure);
        }

        // Existing cookie MUST be rejected immediately after password reset
        HttpResponseMessage protectedAfter = await client.GetAsync(new Uri("/test/protected", UriKind.Relative));
        Assert.Equal(HttpStatusCode.Unauthorized, protectedAfter.StatusCode);
    }

    [Fact]
    public async Task DynamicRbac_ImmediateCacheInvalidation_DisableStaffRevokesCookie_AndAuditLogsQueryWorks()
    {
        await using AppTestFactory factory = new(postgres);
        Guid ownerId = await EnsureOwnerBootstrappedAsync(factory);

        string staffEmail = $"cashier-{Guid.NewGuid():N}@example.com";
        Guid staffId;
        Guid roleId;

        await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
        {
            CreateRoleHandler createRole = scope.ServiceProvider.GetRequiredService<CreateRoleHandler>();
            Result<Guid> roleRes = await createRole.HandleAsync(new CreateRoleRequest
            {
                Name = $"StaffManager-{Guid.NewGuid():N}"[..30],
                Description = "Can view staff",
                PermissionCodes = [StaffPermissions.View]
            });
            Assert.True(roleRes.IsSuccess);
            roleId = roleRes.Value;

            // Owner system role cannot be edited or deleted
            AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Guid ownerRoleId = await db.Roles.AsNoTracking().Where(r => r.IsSystem).Select(r => r.Id).FirstAsync();

            UpdateRoleHandler updateRole = scope.ServiceProvider.GetRequiredService<UpdateRoleHandler>();
            Result editOwnerRes = await updateRole.HandleAsync(new UpdateRoleRequest { RoleId = ownerRoleId, Name = "Hacked" });
            Assert.Equal(ErrorKind.Forbidden, editOwnerRes.Error?.Kind);

            DeleteRoleHandler deleteRole = scope.ServiceProvider.GetRequiredService<DeleteRoleHandler>();
            Result delOwnerRes = await deleteRole.HandleAsync(ownerRoleId);
            Assert.Equal(ErrorKind.Forbidden, delOwnerRes.Error?.Kind);

            // Invite & activate Staff with custom role
            InviteStaffHandler inviteHandler = scope.ServiceProvider.GetRequiredService<InviteStaffHandler>();
            Result<StaffInviteResultDto> invRes = await inviteHandler.HandleAsync(
                ownerId,
                new InviteStaffRequest
                {
                    FullName = "Manager Staff",
                    Email = staffEmail,
                    RoleIds = [roleId]
                });
            Assert.True(invRes.IsSuccess);
            staffId = invRes.Value.UserId;
            string inviteToken = factory.EmailSink.ExtractTokenFromLatestEmail(staffEmail);

            AcceptStaffInviteHandler acceptHandler = scope.ServiceProvider.GetRequiredService<AcceptStaffInviteHandler>();
            Result<Guid> acceptRes = await acceptHandler.HandleAsync(new AcceptStaffInviteRequest
            {
                Token = inviteToken,
                Password = StrongPassword1
            });
            Assert.True(acceptRes.IsSuccess);

            // Last active Owner cannot be disabled or stripped of Owner role
            ToggleStaffStatusHandler toggle = scope.ServiceProvider.GetRequiredService<ToggleStaffStatusHandler>();
            int activeOwnerCount = await db.UserRoles
                .AsNoTracking()
                .Where(ur => ur.RoleId == ownerRoleId)
                .Join(db.Users.AsNoTracking().Where(u => u.IsActive), ur => ur.UserId, u => u.Id, (ur, _) => ur.UserId)
                .CountAsync();

            if (activeOwnerCount == 1)
            {
                Result disableOwner = await toggle.HandleAsync(ownerId, new ToggleStaffStatusRequest { StaffUserId = ownerId, IsActive = false });
                Assert.Equal(ErrorKind.Conflict, disableOwner.Error?.Kind);

                UpdateStaffRolesHandler updateStaffRoles = scope.ServiceProvider.GetRequiredService<UpdateStaffRolesHandler>();
                Result stripOwner = await updateStaffRoles.HandleAsync(ownerId, new UpdateStaffRolesRequest { StaffUserId = ownerId, RoleIds = [roleId] });
                Assert.Equal(ErrorKind.Conflict, stripOwner.Error?.Kind);
            }
        }

        using HttpClient client = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            HandleCookies = true
        });

        using HttpRequestMessage loginReq = new(HttpMethod.Post, "/test/auth/staff-login")
        {
            Content = JsonContent.Create(new LoginRequest { Email = staffEmail, Password = StrongPassword1 })
        };
        loginReq.Headers.Add(AppTestFactory.TestRemoteIpHeader, "10.10.0.5");
        loginReq.Headers.Add("X-Forwarded-For", "198.51.100.42");

        HttpResponseMessage loginResp = await client.SendAsync(loginReq);
        Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);

        // Permission check succeeds (200 OK)
        HttpResponseMessage permAllowed = await client.GetAsync(new Uri("/test/perm/staff-view", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, permAllowed.StatusCode);

        // Revoke staff.view from role -> MUST take effect immediately (403 Forbidden) on next request
        await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
        {
            SetRolePermissionsHandler setPerms = scope.ServiceProvider.GetRequiredService<SetRolePermissionsHandler>();
            Result revokeRes = await setPerms.HandleAsync(new SetRolePermissionsRequest
            {
                RoleId = roleId,
                PermissionCodes = []
            });
            Assert.True(revokeRes.IsSuccess);
        }

        HttpResponseMessage permRevoked = await client.GetAsync(new Uri("/test/perm/staff-view", UriKind.Relative));
        Assert.Equal(HttpStatusCode.Forbidden, permRevoked.StatusCode);

        // Disabling Staff user MUST revoke active HTTP cookie session immediately (401 Unauthorized)
        await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
        {
            ToggleStaffStatusHandler toggle = scope.ServiceProvider.GetRequiredService<ToggleStaffStatusHandler>();
            Result disableRes = await toggle.HandleAsync(ownerId, new ToggleStaffStatusRequest { StaffUserId = staffId, IsActive = false });
            Assert.True(disableRes.IsSuccess);
        }

        HttpResponseMessage afterDisable = await client.GetAsync(new Uri("/test/protected", UriKind.Relative));
        Assert.Equal(HttpStatusCode.Unauthorized, afterDisable.StatusCode);

        // Verify audit_logs captured real client IP (198.51.100.42) & pagination works cleanly
        await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
        {
            ListAuditLogsHandler auditList = scope.ServiceProvider.GetRequiredService<ListAuditLogsHandler>();
            Result<PagedResult<AuditLogItemDto>> logsResult = await auditList.HandleAsync(new AuditLogQueryRequest
            {
                ActorUserId = staffId,
                Action = "auth.login.success",
                Page = 1,
                PageSize = 10
            });

            Assert.True(logsResult.IsSuccess);
            AuditLogItemDto loginLog = Assert.Single(logsResult.Value.Items);
            Assert.Equal("198.51.100.42", loginLog.ClientIp);
        }
    }

    [Fact]
    public async Task NonOwnerManager_CannotEscalateToOwner_ModifyOwner_OrDeleteAssignedRole()
    {
        await using AppTestFactory factory = new(postgres);
        Guid ownerId = await EnsureOwnerBootstrappedAsync(factory);

        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Guid ownerRoleId = await db.Roles.AsNoTracking().Where(r => r.IsSystem).Select(r => r.Id).FirstAsync();

        CreateRoleHandler createRole = scope.ServiceProvider.GetRequiredService<CreateRoleHandler>();
        Result<Guid> managerRoleRes = await createRole.HandleAsync(new CreateRoleRequest
        {
            Name = $"OpsMgr-{Guid.NewGuid():N}"[..24],
            Description = "Manages staff without Owner rights",
            PermissionCodes = [StaffPermissions.View, StaffPermissions.Create, StaffPermissions.AssignRoles, StaffPermissions.Disable]
        });
        Assert.True(managerRoleRes.IsSuccess);
        Guid managerRoleId = managerRoleRes.Value;

        string managerEmail = $"mgr-{Guid.NewGuid():N}@example.com";
        InviteStaffHandler inviteHandler = scope.ServiceProvider.GetRequiredService<InviteStaffHandler>();
        Result<StaffInviteResultDto> mgrInvite = await inviteHandler.HandleAsync(
            ownerId,
            new InviteStaffRequest
            {
                FullName = "Non-Owner Manager",
                Email = managerEmail,
                RoleIds = [managerRoleId]
            });
        Assert.True(mgrInvite.IsSuccess);
        Guid managerId = mgrInvite.Value.UserId;

        AcceptStaffInviteHandler acceptHandler = scope.ServiceProvider.GetRequiredService<AcceptStaffInviteHandler>();
        Result<Guid> acceptRes = await acceptHandler.HandleAsync(new AcceptStaffInviteRequest
        {
            Token = factory.EmailSink.ExtractTokenFromLatestEmail(managerEmail),
            Password = StrongPassword1
        });
        Assert.True(acceptRes.IsSuccess);

        // Non-Owner cannot invite staff into the system Owner role
        Result<StaffInviteResultDto> escalateInvite = await inviteHandler.HandleAsync(
            managerId,
            new InviteStaffRequest
            {
                FullName = "Shadow Owner",
                Email = $"shadow-{Guid.NewGuid():N}@example.com",
                RoleIds = [ownerRoleId]
            });
        Assert.Equal(ErrorKind.Forbidden, escalateInvite.Error?.Kind);

        // Non-Owner cannot self-escalate or modify Owner roles
        UpdateStaffRolesHandler updateRoles = scope.ServiceProvider.GetRequiredService<UpdateStaffRolesHandler>();
        Result selfEscalate = await updateRoles.HandleAsync(
            managerId,
            new UpdateStaffRolesRequest { StaffUserId = managerId, RoleIds = [managerRoleId, ownerRoleId] });
        Assert.Equal(ErrorKind.Forbidden, selfEscalate.Error?.Kind);

        Result modifyOwner = await updateRoles.HandleAsync(
            managerId,
            new UpdateStaffRolesRequest { StaffUserId = ownerId, RoleIds = [managerRoleId] });
        Assert.Equal(ErrorKind.Forbidden, modifyOwner.Error?.Kind);

        // Non-Owner cannot disable or enable an Owner account
        ToggleStaffStatusHandler toggle = scope.ServiceProvider.GetRequiredService<ToggleStaffStatusHandler>();
        Result disableOwner = await toggle.HandleAsync(
            managerId,
            new ToggleStaffStatusRequest { StaffUserId = ownerId, IsActive = false });
        Assert.Equal(ErrorKind.Forbidden, disableOwner.Error?.Kind);

        // Deleting a role with assigned staff returns Conflict, and FK constraint enforces RESTRICT at DB layer
        DeleteRoleHandler deleteRole = scope.ServiceProvider.GetRequiredService<DeleteRoleHandler>();
        Result deleteInUse = await deleteRole.HandleAsync(managerRoleId);
        Assert.Equal(ErrorKind.Conflict, deleteInUse.Error?.Kind);

        PostgresException fkEx = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM roles WHERE id = {managerRoleId}"));
        Assert.Equal(PostgresErrorCodes.RestrictViolation, fkEx.SqlState);
    }

    [Fact]
    public async Task ResendStaffInvite_InvalidatesPriorToken_IssuesFreshToken_AndRejectsActivatedStaff()
    {
        await using AppTestFactory factory = new(postgres);
        Guid ownerId = await EnsureOwnerBootstrappedAsync(factory);

        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        InviteStaffHandler inviteHandler = scope.ServiceProvider.GetRequiredService<InviteStaffHandler>();
        ResendStaffInviteHandler resendHandler = scope.ServiceProvider.GetRequiredService<ResendStaffInviteHandler>();
        AcceptStaffInviteHandler acceptHandler = scope.ServiceProvider.GetRequiredService<AcceptStaffInviteHandler>();
        AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        string staffEmail = $"resend-{Guid.NewGuid():N}@example.com";
        Result<StaffInviteResultDto> inviteRes = await inviteHandler.HandleAsync(
            ownerId,
            new InviteStaffRequest
            {
                FullName = "Pending Staff",
                Email = staffEmail,
                RoleIds = []
            });
        Assert.True(inviteRes.IsSuccess);
        Guid staffId = inviteRes.Value.UserId;
        string oldToken = factory.EmailSink.ExtractTokenFromLatestEmail(staffEmail);

        Result<StaffInviteResultDto> resendRes = await resendHandler.HandleAsync(
            ownerId,
            new ResendStaffInviteRequest { StaffUserId = staffId });
        Assert.True(resendRes.IsSuccess);
        string newToken = factory.EmailSink.ExtractTokenFromLatestEmail(staffEmail);
        Assert.NotEqual(oldToken, newToken);

        Result<Guid> oldAcceptRes = await acceptHandler.HandleAsync(new AcceptStaffInviteRequest
        {
            Token = oldToken,
            Password = StrongPassword1
        });
        Assert.True(oldAcceptRes.IsFailure);

        Result<Guid> newAcceptRes = await acceptHandler.HandleAsync(new AcceptStaffInviteRequest
        {
            Token = newToken,
            Password = StrongPassword1
        });
        Assert.True(newAcceptRes.IsSuccess);

        Result<StaffInviteResultDto> afterActivationResend = await resendHandler.HandleAsync(
            ownerId,
            new ResendStaffInviteRequest { StaffUserId = staffId });
        Assert.False(afterActivationResend.IsSuccess);
        Assert.Equal(ErrorKind.Conflict, afterActivationResend.Error?.Kind);
        Assert.Equal("staff.already_activated", afterActivationResend.Error?.Code);

        bool hasAudit = await db.AuditLogs
            .AsNoTracking()
            .AnyAsync(a => a.Action == "staff.invite.resent" && a.EntityId == staffId.ToString());
        Assert.True(hasAudit);
    }

    private static async Task<Guid> EnsureOwnerBootstrappedAsync(AppTestFactory factory)
    {
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        BootstrapOwnerHandler bootstrap = scope.ServiceProvider.GetRequiredService<BootstrapOwnerHandler>();
        Result<Guid> res = await bootstrap.HandleAsync(new BootstrapOwnerRequest
        {
            FullName = "Primary Owner",
            Email = $"owner-main-{Guid.NewGuid():N}@example.com",
            Password = StrongPassword1
        });

        if (res.IsSuccess)
        {
            return res.Value;
        }

        AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.UserRoles
            .AsNoTracking()
            .Join(db.Roles.AsNoTracking().Where(r => r.IsSystem), ur => ur.RoleId, r => r.Id, (ur, _) => ur.UserId)
            .OrderBy(id => id)
            .FirstAsync();
    }
}
