using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;

namespace TavoSoft.App.Common.Security;

/// <summary>
/// Cryptographic helpers for single-use opaque action tokens (invites, password resets).
/// Raw tokens are NEVER stored in the database; only 64-char lowercase hex SHA-256 hashes are persisted.
/// </summary>
public static class ActionTokenCrypto
{
    public static (string RawToken, string TokenHash) GenerateTokenPair()
    {
        byte[] bytes = RandomNumberGenerator.GetBytes(32);
        string rawToken = WebEncoders.Base64UrlEncode(bytes);
        string tokenHash = ComputeSha256Hex(rawToken);
        return (rawToken, tokenHash);
    }

    public static string ComputeSha256Hex(string rawToken)
    {
        if (string.IsNullOrWhiteSpace(rawToken))
        {
            return string.Empty;
        }

        byte[] utf8 = Encoding.UTF8.GetBytes(rawToken.Trim());
        byte[] hash = SHA256.HashData(utf8);
        return Convert.ToHexStringLower(hash);
    }
}
