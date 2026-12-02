using System;
using System.Buffers;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace JitHub.Core.Services.Gists;

/// <summary>Reads a raw file's text, up to a size limit.</summary>
internal static class GistRawFileContent
{
    public const int MaximumBytes = 10 * 1024 * 1024;

    /// <summary>
    /// Reads the body and decodes it with its declared character set, or
    /// UTF-8. A byte order mark wins over both.
    /// </summary>
    public static async Task<string> ReadTextAsync(HttpContent content, CancellationToken cancellationToken)
    {
        byte[] bytes = await ReadBoundedAsync(content, cancellationToken).ConfigureAwait(false);
        return Decode(bytes, content.Headers.ContentType?.CharSet);
    }

    // Rejects a declared length over the limit before reading, and stops
    // reading one byte past the limit when the length isn't declared.
    private static async Task<byte[]> ReadBoundedAsync(HttpContent content, CancellationToken cancellationToken)
    {
        if (content.Headers.ContentLength is long contentLength && contentLength > MaximumBytes)
        {
            throw new InvalidDataException("This Gist file is too large to preview safely.");
        }

        int capacity = content.Headers.ContentLength is > 0 and <= MaximumBytes
            ? (int)content.Headers.ContentLength.Value
            : 16 * 1024;
        await using Stream stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using MemoryStream buffer = new(capacity);
        byte[] chunk = ArrayPool<byte>.Shared.Rent(64 * 1024);
        try
        {
            while (true)
            {
                int remaining = MaximumBytes - checked((int)buffer.Length);
                int requested = Math.Min(chunk.Length, remaining + 1);
                int read = await stream.ReadAsync(chunk.AsMemory(0, requested), cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    return buffer.ToArray();
                }

                if (read > remaining)
                {
                    throw new InvalidDataException("This Gist file is too large to preview safely.");
                }

                await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(chunk);
        }
    }

    private static string Decode(byte[] bytes, string? charset)
    {
        Encoding encoding = Encoding.UTF8;
        if (!string.IsNullOrWhiteSpace(charset))
        {
            try
            {
                encoding = Encoding.GetEncoding(charset.Trim(' ', '\"', '\''));
            }
            catch (ArgumentException)
            {
                // An unknown character set falls back to UTF-8.
            }
        }

        using MemoryStream stream = new(bytes, writable: false);
        using StreamReader reader = new(stream, encoding, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }
}
