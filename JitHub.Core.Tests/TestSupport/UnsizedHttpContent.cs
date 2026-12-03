using System.Net;

namespace JitHub.Core.Tests.TestSupport;

/// <summary>
/// A response body that doesn't declare its length, like a chunked response,
/// so a reader can't tell its size before reading it.
/// </summary>
internal sealed class UnsizedHttpContent : HttpContent
{
    private readonly byte[] _bytes;

    public UnsizedHttpContent(byte[] bytes)
    {
        _bytes = bytes;
    }

    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
        stream.WriteAsync(_bytes, 0, _bytes.Length);

    protected override bool TryComputeLength(out long length)
    {
        length = 0;
        return false;
    }
}
