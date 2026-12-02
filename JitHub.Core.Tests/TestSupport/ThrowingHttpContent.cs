using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;

namespace JitHub.Core.Tests.TestSupport;

/// <summary>HTTP content whose body throws the given exception when it's read.</summary>
internal sealed class ThrowingHttpContent : HttpContent
{
    private readonly Exception _exception;

    public ThrowingHttpContent(Exception exception)
    {
        _exception = exception;
        Headers.ContentType = new MediaTypeHeaderValue("application/json");
    }

    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
        Task.FromException(_exception);

    protected override Task<Stream> CreateContentReadStreamAsync() =>
        Task.FromException<Stream>(_exception);

    protected override bool TryComputeLength(out long length)
    {
        length = 0;
        return false;
    }
}
