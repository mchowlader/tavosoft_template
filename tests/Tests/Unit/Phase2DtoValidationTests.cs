using TavoSoft.Contracts.Common.Validation;
using TavoSoft.Contracts.Features.Auth;
using TavoSoft.Contracts.Features.Roles;
using TavoSoft.Contracts.Features.Staff;
using Xunit;

namespace TavoSoft.Tests.Unit;

public sealed class Phase2DtoValidationTests
{
    [Fact]
    public void RegisterVisitorRequest_RejectsInvalidInputs()
    {
        RegisterVisitorRequest invalid = new()
        {
            FullName = "A",
            Email = "bad-email",
            Password = "short"
        };

        IReadOnlyDictionary<string, string[]> errors = DtoValidator.Validate(invalid);

        Assert.True(errors.ContainsKey(nameof(RegisterVisitorRequest.FullName)));
        Assert.True(errors.ContainsKey(nameof(RegisterVisitorRequest.Email)));
        Assert.True(errors.ContainsKey(nameof(RegisterVisitorRequest.Password)));
    }

    [Fact]
    public void InviteStaffAndCreateRole_RejectMissingRequiredFields()
    {
        InviteStaffRequest invalidStaff = new() { FullName = "", Email = "not_email" };
        CreateRoleRequest invalidRole = new() { Name = "X" };

        Assert.True(DtoValidator.Validate(invalidStaff).ContainsKey(nameof(InviteStaffRequest.FullName)));
        Assert.True(DtoValidator.Validate(invalidStaff).ContainsKey(nameof(InviteStaffRequest.Email)));
        Assert.True(DtoValidator.Validate(invalidRole).ContainsKey(nameof(CreateRoleRequest.Name)));
    }

    [Fact]
    public void NonEmptyGuid_TrimmedWhitespace_AndCollectionBounds_AreRejected()
    {
        UpdateStaffRolesRequest emptyStaff = new() { StaffUserId = Guid.Empty };
        ToggleStaffStatusRequest emptyToggle = new() { StaffUserId = Guid.Empty, IsActive = false };
        UpdateRoleRequest emptyRoleAndPaddedName = new() { RoleId = Guid.Empty, Name = " A " };
        SetRolePermissionsRequest emptySetPerms = new() { RoleId = Guid.Empty };
        RegisterVisitorRequest paddedVisitorName = new()
        {
            FullName = " A ",
            Email = "valid@example.com",
            Password = "StrongPassword!123"
        };
        InviteStaffRequest oversizedRoles = new()
        {
            FullName = "Valid Name",
            Email = "staff@example.com",
            RoleIds = Enumerable.Range(0, 201).Select(_ => Guid.NewGuid()).ToArray()
        };
        CreateRoleRequest oversizedPerms = new()
        {
            Name = "ValidRole",
            PermissionCodes = Enumerable.Repeat("staff.view", 201).ToArray()
        };

        Assert.True(DtoValidator.Validate(emptyStaff).ContainsKey(nameof(UpdateStaffRolesRequest.StaffUserId)));
        Assert.True(DtoValidator.Validate(emptyToggle).ContainsKey(nameof(ToggleStaffStatusRequest.StaffUserId)));

        IReadOnlyDictionary<string, string[]> roleErrors = DtoValidator.Validate(emptyRoleAndPaddedName);
        Assert.True(roleErrors.ContainsKey(nameof(UpdateRoleRequest.RoleId)));
        Assert.True(roleErrors.ContainsKey(nameof(UpdateRoleRequest.Name)));

        Assert.True(DtoValidator.Validate(emptySetPerms).ContainsKey(nameof(SetRolePermissionsRequest.RoleId)));
        Assert.True(DtoValidator.Validate(paddedVisitorName).ContainsKey(nameof(RegisterVisitorRequest.FullName)));
        Assert.True(DtoValidator.Validate(oversizedRoles).ContainsKey(nameof(InviteStaffRequest.RoleIds)));
        Assert.True(DtoValidator.Validate(oversizedPerms).ContainsKey(nameof(CreateRoleRequest.PermissionCodes)));
    }
}
