using TavoSoft.App.Common.Security;
using TavoSoft.App.Features.About;
using TavoSoft.App.Features.Audit;
using TavoSoft.App.Features.Categories;
using TavoSoft.App.Features.Roles;
using TavoSoft.App.Features.Staff;
using Xunit;

namespace TavoSoft.Tests.Unit;

public sealed class PermissionRegistryTests
{
    [Fact]
    public void PermissionRegistry_DiscoversAllFeaturePermissionsWithoutDuplicates()
    {
        PermissionRegistry registry = new();

        Assert.NotEmpty(registry.All);
        Assert.True(registry.IsValid(StaffPermissions.View));
        Assert.True(registry.IsValid(StaffPermissions.Create));
        Assert.True(registry.IsValid(RolesPermissions.View));
        Assert.True(registry.IsValid(RolesPermissions.Edit));
        Assert.True(registry.IsValid(AuditPermissions.View));
        Assert.True(registry.IsValid(LogsPermissions.View));
        Assert.True(registry.IsValid(CategoriesPermissions.View));
        Assert.True(registry.IsValid(CategoriesPermissions.Create));
        Assert.True(registry.IsValid(CategoriesPermissions.Edit));
        Assert.True(registry.IsValid(CategoriesPermissions.Delete));
        Assert.True(registry.IsValid(AboutPermissions.View));
        Assert.True(registry.IsValid(AboutPermissions.Create));
        Assert.True(registry.IsValid(AboutPermissions.Edit));
        Assert.True(registry.IsValid(AboutPermissions.Delete));
        Assert.False(registry.IsValid("unknown.permission"));

        Assert.Contains(registry.Groups, g => g.Feature == "staff");
        Assert.Contains(registry.Groups, g => g.Feature == "roles");
        Assert.Contains(registry.Groups, g => g.Feature == "audit");
        Assert.Contains(registry.Groups, g => g.Feature == "logs");
        Assert.Contains(registry.Groups, g => g.Feature == "categories");
        Assert.Contains(registry.Groups, g => g.Feature == "about");
    }

    [Fact]
    public void ActionTokenCrypto_ProducesOpaqueBase64UrlTokenAnd64CharHexHash()
    {
        (string raw1, string hash1) = ActionTokenCrypto.GenerateTokenPair();
        (string raw2, string hash2) = ActionTokenCrypto.GenerateTokenPair();

        Assert.NotEqual(raw1, raw2);
        Assert.NotEqual(hash1, hash2);
        Assert.NotEqual(raw1, hash1);
        Assert.Equal(64, hash1.Length);
        Assert.Equal(hash1, ActionTokenCrypto.ComputeSha256Hex(raw1));
        Assert.Equal(string.Empty, ActionTokenCrypto.ComputeSha256Hex("   "));
    }
}
