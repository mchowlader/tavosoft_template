using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using TavoSoft.App.Common.Options;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Common.Storage;
using Xunit;

namespace TavoSoft.Tests.Unit;

public sealed class LocalFileStorageTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(
        Path.GetTempPath(),
        "tavosoft-unit-storage",
        Guid.NewGuid().ToString("N"));

    [Fact]
    public void EnsureDirectoriesExist_CreatesAppNamedPublicAndPrivateFolders_AndPreservesExisting()
    {
        TestHostEnvironment env = new()
        {
            ApplicationName = "AcmeErp.App",
            EnvironmentName = Environments.Production,
            ContentRootPath = Path.Combine(_tempRoot, "publish-app")
        };

        LocalFileStorage storage = new(
            env,
            Options.Create(new StorageOptions { RootPath = Path.Combine(_tempRoot, "shared-uploads") }));

        Assert.Equal("AcmeErp.App", storage.ApplicationFolder);
        Assert.StartsWith(Path.Combine(_tempRoot, "shared-uploads", "AcmeErp.App"), storage.PublicRootPath, StringComparison.Ordinal);
        Assert.DoesNotContain("publish-app", storage.PublicRootPath, StringComparison.OrdinalIgnoreCase);

        storage.EnsureDirectoriesExist();
        Assert.True(Directory.Exists(storage.PublicRootPath));
        Assert.True(Directory.Exists(storage.PrivateRootPath));

        string markerPath = Path.Combine(storage.PrivateRootPath, "keep-me.txt");
        File.WriteAllText(markerPath, "existing-data");

        // Second call must NOT delete or overwrite existing directory contents.
        storage.EnsureDirectoriesExist();
        Assert.True(File.Exists(markerPath));
        Assert.Equal("existing-data", File.ReadAllText(markerPath));
    }

    [Fact]
    public async Task SaveAndRead_PrivateDocument_EnforcesSignaturesAndBlocksTraversal()
    {
        TestHostEnvironment env = new()
        {
            ApplicationName = "ClientPortal.App",
            EnvironmentName = Environments.Production,
            ContentRootPath = Path.Combine(_tempRoot, "app")
        };

        LocalFileStorage storage = new(
            env,
            Options.Create(new StorageOptions { RootPath = Path.Combine(_tempRoot, "uploads") }));

        byte[] pdfBytes = "%PDF-1.7\n1 0 obj\n<<>>\nendobj\n"u8.ToArray();
        await using MemoryStream pdfStream = new(pdfBytes);

        Result<StoredFileResult> saved = await storage.SaveAsync(new SaveFileRequest(
            Content: pdfStream,
            FileName: "invoice.pdf",
            Category: "invoices",
            Visibility: StorageVisibility.Private,
            Preset: FileValidationPreset.DocumentOrImage,
            FileNamePrefix: "inv"));

        Assert.True(saved.IsSuccess);
        Assert.Null(saved.Value.PublicUrl);
        Assert.StartsWith("invoices/inv-", saved.Value.StorageKey, StringComparison.Ordinal);
        Assert.Equal("application/pdf", saved.Value.ContentType);

        Result<StoredFileReadResult> read = await storage.OpenReadAsync(saved.Value.StorageKey, StorageVisibility.Private);
        Assert.True(read.IsSuccess);
        await using (read.Value.Content)
        {
            Assert.Equal(pdfBytes.Length, read.Value.Length);
        }

        // Public read must NOT find a Private file, and traversal must be rejected.
        Result<StoredFileReadResult> wrongVisibility = await storage.OpenReadAsync(saved.Value.StorageKey, StorageVisibility.Public);
        Assert.True(wrongVisibility.IsFailure);

        Result<StoredFileReadResult> traversal = await storage.OpenReadAsync("../../appsettings.json", StorageVisibility.Private);
        Assert.True(traversal.IsFailure);

        Assert.True(storage.DeleteIfExists(saved.Value.StorageKey, StorageVisibility.Private));
        Assert.False(storage.DeleteIfExists(saved.Value.StorageKey, StorageVisibility.Private));
    }

    [Fact]
    public async Task SaveAsync_RejectsSpoofedExtensionAndOversizedStream()
    {
        TestHostEnvironment env = new()
        {
            ApplicationName = "TavoSoft.App",
            EnvironmentName = Environments.Development,
            ContentRootPath = Path.Combine(_tempRoot, "app")
        };

        LocalFileStorage storage = new(
            env,
            Options.Create(new StorageOptions { RootPath = Path.Combine(_tempRoot, "uploads"), MaxFileSizeBytes = 64 }));

        await using MemoryStream fakePng = new("not-a-real-png-header"u8.ToArray());
        Result<StoredFileResult> badSig = await storage.SaveAsync(new SaveFileRequest(
            Content: fakePng,
            FileName: "fake.png",
            Category: "branding"));

        Assert.True(badSig.IsFailure);
        Assert.Equal(ErrorKind.Validation, badSig.Error!.Kind);

        byte[] oversizedPng = new byte[128];
        oversizedPng[0] = 0x89;
        oversizedPng[1] = 0x50;
        oversizedPng[2] = 0x4E;
        oversizedPng[3] = 0x47;
        oversizedPng[4] = 0x0D;
        oversizedPng[5] = 0x0A;
        oversizedPng[6] = 0x1A;
        oversizedPng[7] = 0x0A;

        await using MemoryStream bigStream = new(oversizedPng);
        Result<StoredFileResult> tooBig = await storage.SaveAsync(new SaveFileRequest(
            Content: bigStream,
            FileName: "big.png",
            Category: "branding"));

        Assert.True(tooBig.IsFailure);
        Assert.Equal(ErrorKind.Validation, tooBig.Error!.Kind);

        // Non-seekable stream exceeding MaxBytes (< 4096) must be rejected before creating any disk file.
        byte[] nonSeekableOversized = new byte[2048];
        Array.Copy(oversizedPng, nonSeekableOversized, 8);
        await using NonSeekableStream nonSeekableStream = new(nonSeekableOversized);
        Result<StoredFileResult> nonSeekableTooBig = await storage.SaveAsync(new SaveFileRequest(
            Content: nonSeekableStream,
            FileName: "stream.png",
            Category: "branding",
            MaxBytes: 1024));

        Assert.True(nonSeekableTooBig.IsFailure);
        Assert.Equal(ErrorKind.Validation, nonSeekableTooBig.Error!.Kind);
        string brandingDir = Path.Combine(storage.PublicRootPath, "branding");
        Assert.True(!Directory.Exists(brandingDir) || Directory.GetFiles(brandingDir).Length == 0);

        await using MemoryStream zeroBytes = new([]);
        Result<StoredFileResult> emptyFile = await storage.SaveAsync(new SaveFileRequest(
            Content: zeroBytes,
            FileName: "empty.png",
            Category: "branding"));

        Assert.True(emptyFile.IsFailure);
        Assert.Equal(ErrorKind.Validation, emptyFile.Error!.Kind);
    }

    private sealed class NonSeekableStream(byte[] data) : Stream
    {
        private int _offset;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count)
        {
            int remaining = data.Length - _offset;
            if (remaining <= 0)
            {
                return 0;
            }

            int toCopy = Math.Min(remaining, count);
            Buffer.BlockCopy(data, _offset, buffer, offset, toCopy);
            _offset += toCopy;
            return toCopy;
        }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
        {
            Directory.Delete(_tempRoot, recursive: true);
        }
    }

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "TavoSoft.App";
        public string ContentRootPath { get; set; } = string.Empty;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
