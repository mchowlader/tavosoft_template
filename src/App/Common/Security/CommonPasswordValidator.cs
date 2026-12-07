using Microsoft.AspNetCore.Identity;
using TavoSoft.App.Data.Entities;

namespace TavoSoft.App.Common.Security;

/// <summary>
/// Rejects very common weak passwords and passwords containing the user's name or email local-part.
/// </summary>
public sealed class CommonPasswordValidator : IPasswordValidator<AppUser>
{
    private static readonly HashSet<string> BlockedPasswords = new(StringComparer.OrdinalIgnoreCase)
    {
        "password123", "password1234", "password12345", "1234567890", "12345678901",
        "qwerty12345", "qwertyuiop1", "admin12345", "administrator", "welcome123",
        "letmein123", "passw0rd123", "iloveyou123", "bangladesh1", "dhaka12345",
        "tavosoft123", "changeme12", "abc1234567", "0000000000", "1111111111"
    };

    public Task<IdentityResult> ValidateAsync(
        UserManager<AppUser> manager,
        AppUser user,
        string? password)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(user);

        if (string.IsNullOrWhiteSpace(password))
        {
            return Task.FromResult(IdentityResult.Failed(new IdentityError
            {
                Code = "PasswordEmpty",
                Description = "Password cannot be empty or whitespace."
            }));
        }

        string trimmed = password.Trim();
        if (!string.Equals(password, trimmed, StringComparison.Ordinal))
        {
            return Task.FromResult(IdentityResult.Failed(new IdentityError
            {
                Code = "PasswordEdgeWhitespace",
                Description = "Password cannot start or end with spaces."
            }));
        }

        if (BlockedPasswords.Contains(trimmed))
        {
            return Task.FromResult(IdentityResult.Failed(new IdentityError
            {
                Code = "CommonPassword",
                Description = "This password is too common. Choose a stronger password."
            }));
        }

        string? email = user.Email;
        if (!string.IsNullOrWhiteSpace(email))
        {
            int atIndex = email.IndexOf('@', StringComparison.Ordinal);
            string localPart = atIndex > 0 ? email[..atIndex].Trim() : email.Trim();
            if (localPart.Length >= 4 && trimmed.Contains(localPart, StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(IdentityResult.Failed(new IdentityError
                {
                    Code = "PasswordContainsEmail",
                    Description = "Password must not contain your email address."
                }));
            }
        }

        if (!string.IsNullOrWhiteSpace(user.FullName))
        {
            string[] nameParts = user.FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (string part in nameParts)
            {
                if (part.Length >= 4 && trimmed.Contains(part, StringComparison.OrdinalIgnoreCase))
                {
                    return Task.FromResult(IdentityResult.Failed(new IdentityError
                    {
                        Code = "PasswordContainsName",
                        Description = "Password must not contain your name."
                    }));
                }
            }
        }

        return Task.FromResult(IdentityResult.Success);
    }
}
