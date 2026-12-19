using TavoSoft.App.Common.Results;

namespace TavoSoft.App.Common.Storage;

public enum StorageVisibility
{
    Public = 0,
    Private = 1
}

public enum FileValidationPreset
{
    Image = 0,
    DocumentOrImage = 1
}

public sealed record SaveFileRequest(
    Stream Content,
    string FileName,
    string Category,
    StorageVisibility Visibility = StorageVisibility.Public,
    FileValidationPreset Preset = FileValidationPreset.Image,
    string ErrorFieldName = "File",
    string FileNamePrefix = "",
    long? MaxBytes = null,
    bool ClassifyImageOrientation = false);

public sealed record StoredFileResult(
    string StorageKey,
    string? PublicUrl,
    long SizeBytes,
    string ContentType,
    int? Width = null,
    int? Height = null,
    bool IsSquareOrCompact = false);

public sealed record StoredFileReadResult(
    Stream Content,
    string ContentType,
    string FileName,
    long Length);

public interface IFileStorage
{
    string ApplicationFolder { get; }
    string PublicRootPath { get; }
    string PrivateRootPath { get; }

    /// <summary>
    /// Ensures the application-scoped <c>public</c> and <c>private</c> directories exist.
    /// Safe and idempotent: existing folders and their contents are left untouched.
    /// </summary>
    void EnsureDirectoriesExist();

    Task<Result<StoredFileResult>> SaveAsync(SaveFileRequest request, CancellationToken cancellationToken = default);

    Task<Result<StoredFileReadResult>> OpenReadAsync(
        string storageKey,
        StorageVisibility visibility,
        CancellationToken cancellationToken = default);

    bool DeleteIfExists(string? publicUrlOrKey, StorageVisibility visibility = StorageVisibility.Public);
}
