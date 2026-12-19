using System.Buffers.Binary;
using System.Text;
using Microsoft.Extensions.Options;
using TavoSoft.App.Common.Options;
using TavoSoft.App.Common.Results;

namespace TavoSoft.App.Common.Storage;

/// <summary>
/// Stores runtime uploads outside the application publish directory under
/// <c>{StorageRoot}/{ApplicationFolder}/public</c> and <c>{StorageRoot}/{ApplicationFolder}/private</c>.
/// </summary>
public sealed class LocalFileStorage : IFileStorage
{
    private const string PublicUrlPrefix = "/uploads/";
    private static readonly string[] ImageExtensions = [".png", ".jpg", ".jpeg", ".webp"];
    private static readonly string[] DocumentOrImageExtensions = [".png", ".jpg", ".jpeg", ".webp", ".pdf"];

    private readonly long _defaultMaxBytes;

    public LocalFileStorage(IHostEnvironment environment, IOptions<StorageOptions> options)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(options);

        StorageOptions config = options.Value;
        _defaultMaxBytes = config.MaxFileSizeBytes;

        string rootBase = ResolveStorageRoot(environment, config.RootPath);
        ApplicationFolder = SanitizeSegment(
            string.IsNullOrWhiteSpace(config.ApplicationFolder)
                ? environment.ApplicationName
                : config.ApplicationFolder,
            fallback: "app");

        string appRoot = Path.Combine(rootBase, ApplicationFolder);
        PublicRootPath = Path.GetFullPath(Path.Combine(appRoot, "public"));
        PrivateRootPath = Path.GetFullPath(Path.Combine(appRoot, "private"));
    }

    public string ApplicationFolder { get; }
    public string PublicRootPath { get; }
    public string PrivateRootPath { get; }

    public void EnsureDirectoriesExist()
    {
        if (!Directory.Exists(PublicRootPath))
        {
            Directory.CreateDirectory(PublicRootPath);
        }

        if (!Directory.Exists(PrivateRootPath))
        {
            Directory.CreateDirectory(PrivateRootPath);
        }
    }

    public async Task<Result<StoredFileResult>> SaveAsync(
        SaveFileRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Content);

        string fieldName = string.IsNullOrWhiteSpace(request.ErrorFieldName) ? "File" : request.ErrorFieldName;
        long maxBytes = request.MaxBytes ?? _defaultMaxBytes;

        if (!request.Content.CanRead)
        {
            return ValidationFail(fieldName, "Uploaded file stream is not readable.");
        }

        string ext = Path.GetExtension(request.FileName ?? string.Empty).ToLowerInvariant();
        string[] allowedExtensions = request.Preset == FileValidationPreset.DocumentOrImage
            ? DocumentOrImageExtensions
            : ImageExtensions;

        if (!allowedExtensions.Contains(ext, StringComparer.Ordinal))
        {
            string message = request.Preset == FileValidationPreset.DocumentOrImage
                ? "Only PNG, JPG, JPEG, WebP, or PDF files are allowed."
                : "Only PNG, JPG, JPEG, or WebP images are allowed.";
            return ValidationFail(fieldName, message);
        }

        if (request.Content.CanSeek)
        {
            if (request.Content.Length == 0)
            {
                return ValidationFail(fieldName, "Uploaded file is empty.");
            }

            if (request.Content.Length > maxBytes)
            {
                return ValidationFail(fieldName, $"File size must not exceed {FormatMaxSize(maxBytes)}.");
            }
        }

        byte[] header = new byte[4096];
        int headerBytesRead = await ReadAtMostAsync(request.Content, header, cancellationToken);
        if (headerBytesRead == 0)
        {
            return ValidationFail(fieldName, "Uploaded file is empty.");
        }

        if (headerBytesRead > maxBytes)
        {
            return ValidationFail(fieldName, $"File size must not exceed {FormatMaxSize(maxBytes)}.");
        }

        ReadOnlySpan<byte> headerSpan = header.AsSpan(0, headerBytesRead);
        if (!HasValidSignature(ext, headerSpan))
        {
            return ValidationFail(fieldName, ext == ".pdf" ? "Invalid PDF file content." : "Invalid image file content.");
        }

        int? width = null;
        int? height = null;
        bool isSquareOrCompact = false;
        if (ext != ".pdf" && TryReadImageDimensions(ext, headerSpan, out int parsedWidth, out int parsedHeight))
        {
            width = parsedWidth;
            height = parsedHeight;
            isSquareOrCompact = parsedWidth < parsedHeight * 1.75;
        }

        string safeCategory = SanitizeSegment(request.Category, fallback: "general", lowercase: true);
        EnsureDirectoriesExist();

        string baseRoot = request.Visibility == StorageVisibility.Public ? PublicRootPath : PrivateRootPath;
        string categoryDir = Path.GetFullPath(Path.Combine(baseRoot, safeCategory));
        if (!IsPathInsideRoot(categoryDir, baseRoot))
        {
            return ValidationFail(fieldName, "Invalid storage category.");
        }

        if (!Directory.Exists(categoryDir))
        {
            Directory.CreateDirectory(categoryDir);
        }

        string prefix = BuildPrefix(request.FileNamePrefix, request.ClassifyImageOrientation, width, height, isSquareOrCompact);
        string safeFileName = $"{prefix}{Guid.NewGuid():N}{ext}";
        string targetPath = Path.GetFullPath(Path.Combine(categoryDir, safeFileName));

        long totalWritten = 0;
        try
        {
            await using FileStream writeStream = new(
                targetPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 81920,
                useAsync: true);

            await writeStream.WriteAsync(header.AsMemory(0, headerBytesRead), cancellationToken);
            totalWritten += headerBytesRead;

            byte[] buffer = new byte[81920];
            int bytesRead;
            while ((bytesRead = await request.Content.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken)) > 0)
            {
                totalWritten += bytesRead;
                if (totalWritten > maxBytes)
                {
                    await writeStream.DisposeAsync();
                    TryDeleteQuietly(targetPath);
                    return ValidationFail(fieldName, $"File size must not exceed {FormatMaxSize(maxBytes)}.");
                }

                await writeStream.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);
            }
        }
        catch
        {
            TryDeleteQuietly(targetPath);
            throw;
        }

        string storageKey = $"{safeCategory}/{safeFileName}";
        string? publicUrl = request.Visibility == StorageVisibility.Public
            ? $"{PublicUrlPrefix}{storageKey}"
            : null;

        return Result.Ok(new StoredFileResult(
            StorageKey: storageKey,
            PublicUrl: publicUrl,
            SizeBytes: totalWritten,
            ContentType: ResolveContentType(ext),
            Width: width,
            Height: height,
            IsSquareOrCompact: isSquareOrCompact));
    }

    public Task<Result<StoredFileReadResult>> OpenReadAsync(
        string storageKey,
        StorageVisibility visibility,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!TryResolveSafeFilePath(storageKey, visibility, out string fullPath))
        {
            return Task.FromResult(Result.Fail<StoredFileReadResult>(
                AppError.NotFound("storage.file_not_found", "Requested file was not found.")));
        }

        if (!File.Exists(fullPath))
        {
            return Task.FromResult(Result.Fail<StoredFileReadResult>(
                AppError.NotFound("storage.file_not_found", "Requested file was not found.")));
        }

        FileInfo info = new(fullPath);
        string ext = Path.GetExtension(fullPath).ToLowerInvariant();
        FileStream stream = new(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 81920, useAsync: true);

        return Task.FromResult(Result.Ok(new StoredFileReadResult(
            Content: stream,
            ContentType: ResolveContentType(ext),
            FileName: info.Name,
            Length: info.Length)));
    }

    public bool DeleteIfExists(string? publicUrlOrKey, StorageVisibility visibility = StorageVisibility.Public)
    {
        if (!TryResolveSafeFilePath(publicUrlOrKey, visibility, out string fullPath))
        {
            return false;
        }

        if (!File.Exists(fullPath))
        {
            return false;
        }

        File.Delete(fullPath);
        return true;
    }

    private bool TryResolveSafeFilePath(string? publicUrlOrKey, StorageVisibility visibility, out string fullPath)
    {
        fullPath = string.Empty;
        if (string.IsNullOrWhiteSpace(publicUrlOrKey))
        {
            return false;
        }

        string normalized = publicUrlOrKey.Trim().Replace('\\', '/');
        if (visibility == StorageVisibility.Public && normalized.StartsWith(PublicUrlPrefix, StringComparison.Ordinal))
        {
            normalized = normalized[PublicUrlPrefix.Length..];
        }
        else if (normalized.StartsWith('/'))
        {
            return false;
        }

        string[] segments = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 2)
        {
            return false;
        }

        foreach (string segment in segments)
        {
            if (segment is "." or ".." || segment.Contains(':', StringComparison.Ordinal))
            {
                return false;
            }
        }

        string baseRoot = visibility == StorageVisibility.Public ? PublicRootPath : PrivateRootPath;
        string candidate = Path.GetFullPath(Path.Combine([baseRoot, .. segments]));
        if (!IsPathInsideRoot(candidate, baseRoot))
        {
            return false;
        }

        fullPath = candidate;
        return true;
    }

    private static string ResolveStorageRoot(IHostEnvironment environment, string? configuredRoot)
    {
        if (!string.IsNullOrWhiteSpace(configuredRoot))
        {
            string trimmed = configuredRoot.Trim();
            return Path.IsPathRooted(trimmed)
                ? Path.GetFullPath(trimmed)
                : Path.GetFullPath(Path.Combine(environment.ContentRootPath, trimmed));
        }

        if (environment.IsEnvironment("Testing"))
        {
            return Path.Combine(Path.GetTempPath(), "tavosoft-tests-storage");
        }

        if (environment.IsDevelopment())
        {
            return Path.GetFullPath(Path.Combine(environment.ContentRootPath, "..", "..", "artifacts", "storage"));
        }

        return Path.GetFullPath(Path.Combine(environment.ContentRootPath, "..", "storage"));
    }

    private static string SanitizeSegment(string? raw, string fallback, bool lowercase = false)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return fallback;
        }

        StringBuilder sb = new(raw.Length);
        foreach (char ch in raw.Trim())
        {
            if (char.IsAsciiLetterOrDigit(ch) || ch is '.' or '-' or '_')
            {
                sb.Append(lowercase ? char.ToLowerInvariant(ch) : ch);
            }
            else if (ch is ' ' or '/' or '\\')
            {
                sb.Append('-');
            }
        }

        string cleaned = sb.ToString().Trim('.', '-', '_');
        if (string.IsNullOrWhiteSpace(cleaned) || cleaned.Contains("..", StringComparison.Ordinal))
        {
            return fallback;
        }

        return cleaned;
    }

    private static bool IsPathInsideRoot(string candidatePath, string rootPath)
    {
        string normalizedRoot = Path.GetFullPath(rootPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        string normalizedCandidate = Path.GetFullPath(candidatePath);
        return normalizedCandidate.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<int> ReadAtMostAsync(Stream stream, byte[] buffer, CancellationToken cancellationToken)
    {
        int totalRead = 0;
        while (totalRead < buffer.Length)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(totalRead, buffer.Length - totalRead), cancellationToken);
            if (read == 0)
            {
                break;
            }

            totalRead += read;
        }

        return totalRead;
    }

    private static string BuildPrefix(
        string fileNamePrefix,
        bool classifyImageOrientation,
        int? width,
        int? height,
        bool isSquareOrCompact)
    {
        string cleanPrefix = SanitizeSegment(fileNamePrefix, fallback: string.Empty, lowercase: true);
        if (string.IsNullOrEmpty(cleanPrefix))
        {
            return string.Empty;
        }

        if (classifyImageOrientation)
        {
            bool compact = width is > 0 && height is > 0 && isSquareOrCompact;
            string orientation = compact ? "icon" : "wide";
            return $"{cleanPrefix}-{orientation}-";
        }

        return $"{cleanPrefix}-";
    }

    private static string FormatMaxSize(long maxBytes)
    {
        if (maxBytes % (1024 * 1024) == 0)
        {
            return $"{maxBytes / (1024 * 1024)} MB";
        }

        return $"{Math.Max(1, maxBytes / 1024)} KB";
    }

    private static void TryDeleteQuietly(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Ignore cleanup failure on aborted write.
        }
    }

    private static string ResolveContentType(string ext) => ext switch
    {
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".webp" => "image/webp",
        ".pdf" => "application/pdf",
        _ => "application/octet-stream"
    };

    private static Result<StoredFileResult> ValidationFail(string fieldName, string message) =>
        Result.Fail<StoredFileResult>(AppError.Validation(new Dictionary<string, string[]> { [fieldName] = [message] }));

    private static bool HasValidSignature(string ext, ReadOnlySpan<byte> header)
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

        if (ext == ".pdf")
        {
            return header.Length >= 5
                && header[0] == (byte)'%' && header[1] == (byte)'P' && header[2] == (byte)'D'
                && header[3] == (byte)'F' && header[4] == (byte)'-';
        }

        return false;
    }

    internal static bool TryReadImageDimensions(string ext, ReadOnlySpan<byte> header, out int width, out int height)
    {
        width = 0;
        height = 0;

        if (ext == ".png")
        {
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

            if (header[12] == (byte)'V' && header[13] == (byte)'P' && header[14] == (byte)'8' && header[15] == (byte)'X')
            {
                width = 1 + (header[24] | (header[25] << 8) | (header[26] << 16));
                height = 1 + (header[27] | (header[28] << 8) | (header[29] << 16));
                return width > 0 && height > 0;
            }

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
