using Moq;
using HawalaExchange.Infrastructure.Data;
using HawalaExchange.Web.Services;
using System.Text;
using Xunit;

namespace HawalaExchange.NavigationTests;

public class AuditCompressionTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("یک تغییر کوتاه")]
    public void Small_and_null_values_keep_their_exact_legacy_form(string? text)
    {
        var value = AuditPayloadCodec.Pack(text);
        Assert.Equal(text, value.Plain);
        Assert.Null(value.Compressed);
    }

    [Fact]
    public void Large_unicode_json_roundtrips_without_losing_any_character()
    {
        var text = string.Concat(Enumerable.Repeat("{\"مبلغ\":125000,\"گیرنده\":\"مشتری کابل 😀\",\"previous\":null}\n", 1000));
        var value = AuditPayloadCodec.Pack(text);
        Assert.Null(value.Plain);
        Assert.NotNull(value.Compressed);
        Assert.True(value.Compressed.Length < Encoding.Unicode.GetByteCount(text) / 5);
        Assert.Equal(text, AuditPayloadCodec.Unpack(value.Compressed));
    }
}

public class BackupArchiveTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "hawala-archive-" + Guid.NewGuid().ToString("N"));
    public BackupArchiveTests() => Directory.CreateDirectory(directory);
    [Fact]
    public async Task Archive_is_lossless_and_never_removes_the_raw_backup()
    {
        var raw = Path.Combine(directory, "source.bak");
        var bytes = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("حواله، حسابداری و لاگ‌ها\n", 10000)));
        await File.WriteAllBytesAsync(raw, bytes);
        var archive = await VerifiedBackupArchive.CreateAsync(raw, default);
        Assert.True(File.Exists(raw));
        Assert.True(new FileInfo(archive).Length < bytes.Length / 4);
        var restored = Path.Combine(directory, "restored.bak");
        await VerifiedBackupArchive.ExpandAsync(archive, restored, default);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(restored));
    }
    [Fact]
    public async Task Damaged_archive_never_replaces_an_existing_restore_target()
    {
        var raw = Path.Combine(directory, "source.bak");
        await File.WriteAllTextAsync(raw, new string('x', 10000));
        var archive = await VerifiedBackupArchive.CreateAsync(raw, default);
        var bytes = await File.ReadAllBytesAsync(archive);
        await File.WriteAllBytesAsync(archive, bytes[..(bytes.Length / 2)]);
        var destination = Path.Combine(directory, "restored.bak");
        await File.WriteAllTextAsync(destination, "keep");
        await Assert.ThrowsAnyAsync<Exception>(() => VerifiedBackupArchive.ExpandAsync(archive, destination, default));
        Assert.Equal("keep", await File.ReadAllTextAsync(destination));
        Assert.True(File.Exists(raw));
    }
    [Fact]
    public async Task Cancellation_preserves_raw_and_previous_archive()
    {
        var raw = Path.Combine(directory, "source.bak");
        await File.WriteAllTextAsync(raw, new string('x', 10000));
        var archive = await VerifiedBackupArchive.CreateAsync(raw, default);
        var previous = await File.ReadAllBytesAsync(archive);
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => VerifiedBackupArchive.CreateAsync(raw, cancelled.Token));
        Assert.Equal(previous, await File.ReadAllBytesAsync(archive));
        Assert.True(File.Exists(raw));
    }
    public void Dispose()
    {
        // Only this test-owned, randomly named directory can be removed.
        var full = Path.GetFullPath(directory);
        if (full.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) && Path.GetFileName(full).StartsWith("hawala-archive-"))
            Directory.Delete(full, true);
    }
}

public class BackupCompressionPipelineTests : IDisposable
{
    private readonly string directory=Path.Combine(Path.GetTempPath(),"hawala-archive-worker-"+Guid.NewGuid().ToString("N"));
    private static readonly DateTimeOffset Noon=new(2026,12,1,8,0,0,TimeSpan.Zero);
    [Fact]
    public async Task Raw_is_removed_only_after_sql_verify_archive_verify_and_durable_completion()
    {
        var verified=false;
        var runner=new Moq.Mock<IDatabaseBackupRunner>();
        runner.Setup(x=>x.CreateAsync(Moq.It.IsAny<string>(),Moq.It.IsAny<CancellationToken>())).ReturnsAsync("new.bak");
        runner.Setup(x=>x.VerifyAsync("new.bak",Moq.It.IsAny<CancellationToken>())).Callback(()=>verified=true).Returns(Task.CompletedTask);
        var archive=new Moq.Mock<IDatabaseBackupArchiver>();
        archive.Setup(x=>x.ArchiveAsync("new.bak",Moq.It.IsAny<CancellationToken>())).Callback(()=>Assert.True(verified)).ReturnsAsync("new.bak.gz");
        archive.Setup(x=>x.RemoveVerifiedRaw("new.bak","new.bak.gz")).Callback(()=>{
            var marker=Directory.GetFiles(directory,"*.completed").Single();
            Assert.Equal("new.bak.gz",File.ReadAllText(marker));
        });
        var options=Microsoft.Extensions.Options.Options.Create(new DatabaseBackupOptions{Directory=directory});
        var worker=new DatabaseBackupWorker(options,runner.Object,Microsoft.Extensions.Logging.Abstractions.NullLogger<DatabaseBackupWorker>.Instance,archive.Object);
        await worker.RunDueAsync(Noon,default);
        archive.Verify(x=>x.RemoveVerifiedRaw("new.bak","new.bak.gz"),Moq.Times.Once);
    }
    [Fact]
    public async Task Inaccessible_archive_retains_verified_raw_backup_and_never_deletes_it()
    {
        var runner=new Moq.Mock<IDatabaseBackupRunner>();
        runner.Setup(x=>x.CreateAsync(Moq.It.IsAny<string>(),Moq.It.IsAny<CancellationToken>())).ReturnsAsync("new.bak");
        var archive=new Moq.Mock<IDatabaseBackupArchiver>();
        archive.Setup(x=>x.ArchiveAsync("new.bak",Moq.It.IsAny<CancellationToken>())).ThrowsAsync(new UnauthorizedAccessException());
        var options=Microsoft.Extensions.Options.Options.Create(new DatabaseBackupOptions{Directory=directory});
        var worker=new DatabaseBackupWorker(options,runner.Object,Microsoft.Extensions.Logging.Abstractions.NullLogger<DatabaseBackupWorker>.Instance,archive.Object);
        await worker.RunDueAsync(Noon,default);
        Assert.Equal("new.bak",File.ReadAllText(Directory.GetFiles(directory,"*.completed").Single()));
        archive.Verify(x=>x.RemoveVerifiedRaw(Moq.It.IsAny<string>(),Moq.It.IsAny<string>()),Moq.Times.Never);
    }
    public void Dispose()
    {
        var full=Path.GetFullPath(directory);
        if(Directory.Exists(full)&&full.StartsWith(Path.GetFullPath(Path.GetTempPath()),StringComparison.OrdinalIgnoreCase)&&Path.GetFileName(full).StartsWith("hawala-archive-worker-"))Directory.Delete(full,true);
    }
}
