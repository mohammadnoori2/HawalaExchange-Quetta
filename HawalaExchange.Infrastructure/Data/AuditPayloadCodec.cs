using System.IO.Compression;
using System.Text;

namespace HawalaExchange.Infrastructure.Data;

public static class AuditPayloadCodec
{
    private static readonly Encoding Utf16 = new UnicodeEncoding(false, false, true);
    public sealed record Payload(string? Plain, byte[]? Compressed);
    public static Payload Pack(string? text)
    {
        if (text is null || text.Length < 512) return new(text, null);
        byte[] bytes;
        try { bytes = Utf16.GetBytes(text); }
        catch (EncoderFallbackException) { return new(text, null); }
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.SmallestSize, leaveOpen: true)) gzip.Write(bytes);
        var compressed = output.ToArray();
        return compressed.Length < bytes.Length ? new(null, compressed) : new(text, null);
    }
    public static string Unpack(byte[] bytes)
    {
        using var input = new MemoryStream(bytes);
        using var gzip = new GZipStream(input, CompressionMode.Decompress);
        using var reader = new StreamReader(gzip, Utf16, detectEncodingFromByteOrderMarks: false);
        return reader.ReadToEnd();
    }
}
