using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TavoSoft.App.Common.Security;
using TavoSoft.App.Data.Entities;
using Xunit;

namespace TavoSoft.Tests.Unit;

public sealed class CommonPasswordValidatorTests
{
    private sealed class TestUserStore : IUserStore<AppUser>
    {
        public Task<IdentityResult> CreateAsync(AppUser user, CancellationToken cancellationToken) => Task.FromResult(IdentityResult.Success);
        public Task<IdentityResult> DeleteAsync(AppUser user, CancellationToken cancellationToken) => Task.FromResult(IdentityResult.Success);
        public void Dispose() { }
        public Task<AppUser?> FindByIdAsync(string userId, CancellationToken cancellationToken) => Task.FromResult<AppUser?>(null);
        public Task<AppUser?> FindByNameAsync(string normalizedUserName, CancellationToken cancellationToken) => Task.FromResult<AppUser?>(null);
        public Task<string?> GetNormalizedUserNameAsync(AppUser user, CancellationToken cancellationToken) => Task.FromResult(user.NormalizedUserName);
        public Task<string> GetUserIdAsync(AppUser user, CancellationToken cancellationToken) => Task.FromResult(user.Id.ToString());
        public Task<string?> GetUserNameAsync(AppUser user, CancellationToken cancellationToken) => Task.FromResult(user.UserName);
        public Task SetNormalizedUserNameAsync(AppUser user, string? normalizedName, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task SetUserNameAsync(AppUser user, string? userName, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<IdentityResult> UpdateAsync(AppUser user, CancellationToken cancellationToken) => Task.FromResult(IdentityResult.Success);
    }

    private static UserManager<AppUser> CreateUserManager() =>
        new(
            new TestUserStore(),
            Options.Create(new IdentityOptions()),
            new PasswordHasher<AppUser>(),
            [],
            [],
            new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(),
            services: null!,
            NullLogger<UserManager<AppUser>>.Instance);

    [Theory]
    [InlineData("Password123")]
    [InlineData("Qwerty12345")]
    [InlineData("TavoSoft123")]
    [InlineData("   ")]
    [InlineData(" V3ryStr0ng!Cedar9")]
    [InlineData("V3ryStr0ng!Cedar9 ")]
    public async Task ValidateAsync_CommonOrEmptyPassword_Fails(string candidate)
    {
        using UserManager<AppUser> manager = CreateUserManager();
        CommonPasswordValidator validator = new();
        AppUser user = new() { Id = Guid.CreateVersion7(), FullName = "Rahim Uddin", Email = "rahim@example.com" };

        IdentityResult result = await validator.ValidateAsync(manager, user, candidate);

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task ValidateAsync_PasswordContainingEmailOrName_Fails()
    {
        using UserManager<AppUser> manager = CreateUserManager();
        CommonPasswordValidator validator = new();
        AppUser user = new() { Id = Guid.CreateVersion7(), FullName = "Karim Hossain", Email = "karim.sales@example.com" };

        IdentityResult emailResult = await validator.ValidateAsync(manager, user, "Mykarim.sales99");
        IdentityResult nameResult = await validator.ValidateAsync(manager, user, "HossainPass99");

        Assert.False(emailResult.Succeeded);
        Assert.False(nameResult.Succeeded);
    }

    [Fact]
    public async Task ValidateAsync_StrongIndependentPassword_Succeeds()
    {
        using UserManager<AppUser> manager = CreateUserManager();
        CommonPasswordValidator validator = new();
        AppUser user = new() { Id = Guid.CreateVersion7(), FullName = "Karim Hossain", Email = "karim.sales@example.com" };

        IdentityResult result = await validator.ValidateAsync(manager, user, "V3ryStr0ng!Cedar9");

        Assert.True(result.Succeeded);
    }
}
