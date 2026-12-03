using System.Buffers;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace HawalaExchange.Web.Services;

/// <summary>Standard GZip plus a SHA-256/length receipt; originals are never removed here.</summary>
public static class VerifiedBackupArchive
{
    private sealed record Receipt(int Version, long Length, string Sha256);
    public static async Task<string> CreateAsync(string source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var archive = source + ".gz";
        var temporary = archive + ".partial-" + Guid.NewGuid().ToString("N");
        try
        {
            await using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 131072, true);
            if (input.Length == 0) throw new InvalidDataException("Cannot archive an empty backup.");
            Receipt receipt;
            if (File.Exists(archive))
            {
                receipt = await HashAsync(input, null, cancellationToken);
                var existing = await ReadGzipAsync(archive, null, cancellationToken, receipt.Length);
                if (receipt != existing) throw new InvalidDataException("An archive with different content already exists; it was preserved.");
            }
            else
            {
                await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 131072, true))
                {
                    RestrictPermissions(temporary);
                    await using (var gzip = new GZipStream(output, CompressionLevel.SmallestSize, true))
                        receipt = await HashAsync(input, gzip, cancellationToken);
                    await output.FlushAsync(cancellationToken);
                }
                if (receipt != await ReadGzipAsync(temporary, null, cancellationToken, receipt.Length))
                    throw new InvalidDataException("Backup archive failed its byte-for-byte integrity check.");
                cancellationToken.ThrowIfCancellationRequested();
                File.Move(temporary, archive, overwrite: false);
            }
            await WriteReceiptAsync(archive, receipt, cancellationToken);
            return archive;
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    public static async Task ExpandAsync(string archive, string destination, CancellationToken cancellationToken)
    {
        if (Path.GetFullPath(archive).Equals(Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The restore destination must differ from the archive.", nameof(destination));
        var receipt = JsonSerializer.Deserialize<Receipt>(await File.ReadAllTextAsync(archive + ".manifest.json", cancellationToken))
            ?? throw new InvalidDataException("Missing backup integrity receipt.");
        if (receipt.Version != 1 || receipt.Length <= 0 || receipt.Sha256 is null || receipt.Sha256.Length != 64)
            throw new InvalidDataException("Invalid backup integrity receipt.");
        var temporary = destination + ".partial-" + Guid.NewGuid().ToString("N");
        try
        {
            await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 131072, true))
            {
                RestrictPermissions(temporary);
                if (receipt != await ReadGzipAsync(archive, output, cancellationToken, receipt.Length))
                    throw new InvalidDataException("Backup archive checksum or length does not match its receipt.");
                await output.FlushAsync(cancellationToken);
            }
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, destination, overwrite: true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private static async Task<Receipt> ReadGzipAsync(string path, Stream? output, CancellationToken ct, long maximumLength)
    {
        await using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 131072, true);
        await using var gzip = new GZipStream(input, CompressionMode.Decompress);
        return await HashAsync(gzip, output, ct, maximumLength);
    }
    private static async Task<Receipt> HashAsync(Stream input, Stream? output, CancellationToken ct, long maximumLength = long.MaxValue)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = ArrayPool<byte>.Shared.Rent(131072);
        long length = 0;
        try
        {
            int count;
            while ((count = await input.ReadAsync(buffer.AsMemory(), ct)) > 0)
            {
                hash.AppendData(buffer, 0, count);
                length = checked(length + count);
                if (length > maximumLength) throw new InvalidDataException("Expanded backup exceeds its declared length.");
                if (output is not null) await output.WriteAsync(buffer.AsMemory(0, count), ct);
            }
            return new(1, length, Convert.ToHexString(hash.GetHashAndReset()));
        }
        finally { ArrayPool<byte>.Shared.Return(buffer, clearArray: true); }
    }
    private static async Task WriteReceiptAsync(string archive, Receipt receipt, CancellationToken ct)
    {
        var target = archive + ".manifest.json";
        var temporary = target + ".partial-" + Guid.NewGuid().ToString("N");
        try
        {
            await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(receipt), ct);
            RestrictPermissions(temporary);
            File.Move(temporary, target, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
    private static void RestrictPermissions(string path)
    {
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }
}

public interface IDatabaseBackupArchiver
{
    Task<string> ArchiveAsync(string rawPath, CancellationToken cancellationToken);
    void RemoveVerifiedRaw(string rawPath, string archivePath);
}

public sealed class DatabaseBackupArchiver(Microsoft.Extensions.Options.IOptions<DatabaseBackupOptions> options) : IDatabaseBackupArchiver
{
    public Task<string> ArchiveAsync(string rawPath, CancellationToken cancellationToken)
        => options.Value.CompressSqlServerBackups && rawPath.EndsWith(".bak", StringComparison.OrdinalIgnoreCase)
            ? VerifiedBackupArchive.CreateAsync(rawPath, cancellationToken)
            : Task.FromResult(rawPath);

    public void RemoveVerifiedRaw(string rawPath, string archivePath)
    {
        if (options.Value.RemoveRawAfterCompression && archivePath == rawPath + ".gz" &&
            File.Exists(archivePath) && File.Exists(archivePath + ".manifest.json"))
            File.Delete(rawPath);
    }
}
