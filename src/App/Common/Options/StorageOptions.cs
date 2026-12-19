using System.ComponentModel.DataAnnotations;

namespace TavoSoft.App.Common.Options;

/// <summary>
/// Controls where runtime uploaded files live outside the application publish directory.
/// Files are isolated automatically under an application-named subfolder with separate
/// <c>public</c> and <c>private</c> directories.
/// </summary>
public sealed class StorageOptions
{
    public const string SectionName = "Storage";

    /// <summary>
    /// Base directory for runtime uploads across applications (absolute or relative to ContentRoot).
    /// When empty, defaults to a folder outside the publish/content root.
    /// </summary>
    [StringLength(260)]
    public string? RootPath { get; init; }

    /// <summary>
    /// Optional explicit folder name under <see cref="RootPath"/>.
    /// When empty, automatically uses the sanitized <c>IHostEnvironment.ApplicationName</c>.
    /// </summary>
    [StringLength(100)]
    public string? ApplicationFolder { get; init; }

    [Range(1024, 50 * 1024 * 1024)]
    public long MaxFileSizeBytes { get; init; } = 2 * 1024 * 1024;
}
