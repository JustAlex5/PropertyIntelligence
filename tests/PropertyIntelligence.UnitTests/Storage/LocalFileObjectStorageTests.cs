using Microsoft.Extensions.Options;
using PropertyIntelligence.Infrastructure.Storage;

namespace PropertyIntelligence.UnitTests.Storage;

public sealed class LocalFileObjectStorageTests
{
    [Fact]
    public async Task Writes_and_reads_using_server_key_not_original_filename()
    {
        var root = NewRoot();
        var storage = Create(root);
        var key = $"org/{Guid.NewGuid():N}/{Guid.NewGuid():N}";
        await using var input = new MemoryStream("hello-asset"u8.ToArray());
        var written = await storage.PutAsync(key, input, "text/plain", CancellationToken.None);
        Assert.Equal(11, written.ByteSize);
        Assert.False(Directory.EnumerateFiles(root, "logo.png", SearchOption.AllDirectories).Any());

        await using var read = await storage.OpenReadAsync(key, CancellationToken.None);
        using var reader = new StreamReader(read);
        Assert.Equal("hello-asset", await reader.ReadToEndAsync());
        Assert.True(await storage.ExistsAsync(key, CancellationToken.None));

        await storage.DeleteAsync(key, CancellationToken.None);
        Assert.False(await storage.ExistsAsync(key, CancellationToken.None));
    }

    [Theory]
    [InlineData("../secret")]
    [InlineData("..\\secret")]
    [InlineData("/tmp/abs")]
    [InlineData("org/../outside")]
    public async Task Rejects_path_traversal_keys(string key)
    {
        var storage = Create(NewRoot());
        await using var input = new MemoryStream("x"u8.ToArray());
        await Assert.ThrowsAsync<ArgumentException>(() => storage.PutAsync(key, input, "text/plain", CancellationToken.None));
    }

    [Fact]
    public async Task Failed_write_does_not_leave_temp_or_final_file()
    {
        var root = NewRoot();
        var storage = Create(root);
        var key = $"org/{Guid.NewGuid():N}/{Guid.NewGuid():N}";
        await Assert.ThrowsAsync<IOException>(() => storage.PutAsync(key, new ThrowingStream(), "text/plain", CancellationToken.None));
        Assert.Empty(Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories));
    }

    private static LocalFileObjectStorage Create(string root) =>
        new(Options.Create(new ObjectStorageOptions { LocalRoot = root }));

    private static string NewRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "pi-storage-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    private sealed class ThrowingStream : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => 0; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new IOException("forced write failure");
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
