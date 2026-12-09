using System.Buffers.Binary;
using TavoSoft.App.Common.Results;

namespace TavoSoft.App.Features.Settings;

public sealed class LogoStorageService(IWebHostEnvironment environment)
{
    public const long MaxFileSizeBytes = 2 * 1024 * 1024;
    private static readonly string[] AllowedExtensions = [".png", ".jpg", ".jpeg", ".webp"];

    public async Task<Result<string>> SaveLogoAsync(
        IFormFile file,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(file);

        if (file.Length == 0)
        {
            return ValidationFail("Uploaded logo file is empty.");
        }

        if (file.Length > MaxFileSizeBytes)
        {
            return ValidationFail("Logo file size must not exceed 2 MB.");
        }

        string ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!AllowedExtensions.Contains(ext, StringComparer.Ordinal))
        {
            return ValidationFail("Only PNG, JPG, JPEG, or WebP images are allowed.");
        }

        byte[] header = new byte[4096];
        await using Stream readStream = file.OpenReadStream();
        int bytesRead = await readStream.ReadAsync(header.AsMemory(0, header.Length), cancellationToken);
        ReadOnlySpan<byte> headerSpan = header.AsSpan(0, bytesRead);
        if (!HasValidImageSignature(ext, headerSpan))
        {
            return ValidationFail("Invalid image file content.");
        }

        bool isSquareOrCompact = TryReadImageDimensions(ext, headerSpan, out int width, out int height)
            && width > 0
            && height > 0
            && width < height * 1.75;

        string brandingDir = GetBrandingDirectory();
        Directory.CreateDirectory(brandingDir);

        string prefix = isSquareOrCompact ? "logo-icon" : "logo-wide";
        string safeFileName = $"{prefix}-{Guid.NewGuid():N}{ext}";
        string targetPath = Path.Combine(brandingDir, safeFileName);

        readStream.Position = 0;
        await using (FileStream writeStream = new(targetPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
        {
            await readStream.CopyToAsync(writeStream, cancellationToken);
        }

        return Result.Ok($"/uploads/branding/{safeFileName}");
    }

    public void DeleteLogoIfSafe(string? logoPath)
    {
        if (string.IsNullOrWhiteSpace(logoPath)
            || !logoPath.StartsWith("/uploads/branding/", StringComparison.Ordinal))
        {
            return;
        }

        string fileName = Path.GetFileName(logoPath);
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return;
        }

        string brandingDir = GetBrandingDirectory();
        string fullPath = Path.GetFullPath(Path.Combine(brandingDir, fileName));
        string normalizedDir = Path.GetFullPath(brandingDir);
        if (fullPath.StartsWith(normalizedDir, StringComparison.OrdinalIgnoreCase) && File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }
    }

    private string GetBrandingDirectory()
    {
        string webRoot = string.IsNullOrWhiteSpace(environment.WebRootPath)
            ? Path.Combine(environment.ContentRootPath, "wwwroot")
            : environment.WebRootPath;

        return Path.Combine(webRoot, "uploads", "branding");
    }

    private static Result<string> ValidationFail(string message) =>
        Result.Fail<string>(AppError.Validation(new Dictionary<string, string[]> { ["LogoFile"] = [message] }));

    private static bool HasValidImageSignature(string ext, ReadOnlySpan<byte> header)
    {
        if (ext == ".png")
        {
            return header.Length >= 8
                && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47
                && header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A;
        }

        if (ext is ".jpg" or ".jpeg")
        {
            return header.Length >= 3
                && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF;
        }

        if (ext == ".webp")
        {
            return header.Length >= 12
                && header[0] == 0x52 && header[1] == 0x49 && header[2] == 0x46 && header[3] == 0x46
                && header[8] == 0x57 && header[9] == 0x45 && header[10] == 0x42 && header[11] == 0x50;
        }

        return false;
    }

    internal static bool TryReadImageDimensions(string ext, ReadOnlySpan<byte> header, out int width, out int height)
    {
        width = 0;
        height = 0;

        if (ext == ".png")
        {
            // PNG IHDR chunk: 8-byte signature + 4-byte length + 4-byte "IHDR" + 4-byte width + 4-byte height
            if (header.Length < 24)
            {
                return false;
            }

            if (header[12] != (byte)'I' || header[13] != (byte)'H' || header[14] != (byte)'D' || header[15] != (byte)'R')
            {
                return false;
            }

            width = (int)BinaryPrimitives.ReadUInt32BigEndian(header.Slice(16, 4));
            height = (int)BinaryPrimitives.ReadUInt32BigEndian(header.Slice(20, 4));
            return width > 0 && height > 0;
        }

        if (ext == ".webp")
        {
            if (header.Length < 30)
            {
                return false;
            }

            // VP8X (extended): 24-bit LE width-1 at 24..26, height-1 at 27..29
            if (header[12] == (byte)'V' && header[13] == (byte)'P' && header[14] == (byte)'8' && header[15] == (byte)'X')
            {
                width = 1 + (header[24] | (header[25] << 8) | (header[26] << 16));
                height = 1 + (header[27] | (header[28] << 8) | (header[29] << 16));
                return width > 0 && height > 0;
            }

            // VP8L (lossless): signature 0x2F at byte 20, packed 14-bit width-1 & height-1 at 21..24
            if (header[12] == (byte)'V' && header[13] == (byte)'P' && header[14] == (byte)'8' && header[15] == (byte)'L')
            {
                if (header[20] != 0x2F)
                {
                    return false;
                }

                uint bits = BinaryPrimitives.ReadUInt32LittleEndian(header.Slice(21, 4));
                width = (int)(bits & 0x3FFF) + 1;
                height = (int)((bits >> 14) & 0x3FFF) + 1;
                return width > 0 && height > 0;
            }

            // VP8  (lossy): uint16 LE width at 26..27, height at 28..29
            if (header[12] == (byte)'V' && header[13] == (byte)'P' && header[14] == (byte)'8' && header[15] == (byte)' ')
            {
                width = BinaryPrimitives.ReadUInt16LittleEndian(header.Slice(26, 2)) & 0x3FFF;
                height = BinaryPrimitives.ReadUInt16LittleEndian(header.Slice(28, 2)) & 0x3FFF;
                return width > 0 && height > 0;
            }

            return false;
        }

        if (ext is ".jpg" or ".jpeg")
        {
            int pos = 2;
            while (pos + 4 < header.Length)
            {
                if (header[pos] != 0xFF)
                {
                    pos++;
                    continue;
                }

                while (pos < header.Length && header[pos] == 0xFF)
                {
                    pos++;
                }

                if (pos >= header.Length)
                {
                    break;
                }

                byte marker = header[pos++];
                if (marker is 0xD8 or 0xD9 or 0x01 || (marker >= 0xD0 && marker <= 0xD7))
                {
                    continue;
                }

                if (pos + 2 > header.Length)
                {
                    break;
                }

                int segmentLength = BinaryPrimitives.ReadUInt16BigEndian(header.Slice(pos, 2));
                if (segmentLength < 2)
                {
                    break;
                }

                if (marker is 0xC0 or 0xC1 or 0xC2)
                {
                    if (pos + 7 > header.Length)
                    {
                        return false;
                    }

                    height = BinaryPrimitives.ReadUInt16BigEndian(header.Slice(pos + 3, 2));
                    width = BinaryPrimitives.ReadUInt16BigEndian(header.Slice(pos + 5, 2));
                    return width > 0 && height > 0;
                }

                pos += segmentLength;
            }
        }

        return false;
    }
}
