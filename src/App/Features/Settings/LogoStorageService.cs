using TavoSoft.App.Common.Results;

namespace TavoSoft.App.Features.Settings;

public sealed class LogoStorageService(IWebHostEnvironment environment)
{
    public const long MaxFileSizeBytes = 2 * 1024 * 1024;
    private static readonly string[] AllowedExtensions = [".png", ".jpg", ".jpeg", ".webp"];

    public async Task<Result<string>> SaveLogoAsync(
        IFormFile file,
        string? previousLogoPath,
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

        byte[] header = new byte[12];
        await using Stream readStream = file.OpenReadStream();
        int bytesRead = await readStream.ReadAsync(header.AsMemory(0, header.Length), cancellationToken);
        if (!HasValidImageSignature(ext, header.AsSpan(0, bytesRead)))
        {
            return ValidationFail("Invalid image file content.");
        }

        string webRoot = string.IsNullOrWhiteSpace(environment.WebRootPath)
            ? Path.Combine(environment.ContentRootPath, "wwwroot")
            : environment.WebRootPath;

        string brandingDir = Path.Combine(webRoot, "uploads", "branding");
        Directory.CreateDirectory(brandingDir);

        string safeFileName = $"logo-{Guid.NewGuid():N}{ext}";
        string targetPath = Path.Combine(brandingDir, safeFileName);

        readStream.Position = 0;
        await using (FileStream writeStream = new(targetPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
        {
            await readStream.CopyToAsync(writeStream, cancellationToken);
        }

        DeletePreviousLogoIfSafe(brandingDir, previousLogoPath);
        return Result.Ok($"/uploads/branding/{safeFileName}");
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

    private static void DeletePreviousLogoIfSafe(string brandingDir, string? previousLogoPath)
    {
        if (string.IsNullOrWhiteSpace(previousLogoPath)
            || !previousLogoPath.StartsWith("/uploads/branding/", StringComparison.Ordinal))
        {
            return;
        }

        string fileName = Path.GetFileName(previousLogoPath);
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return;
        }

        string fullPath = Path.GetFullPath(Path.Combine(brandingDir, fileName));
        string normalizedDir = Path.GetFullPath(brandingDir);
        if (fullPath.StartsWith(normalizedDir, StringComparison.OrdinalIgnoreCase) && File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }
    }
}
