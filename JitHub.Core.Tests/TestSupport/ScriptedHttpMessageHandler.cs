using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace JitHub.Core.Tests.TestSupport;

/// <summary>
/// Records every HTTP request and answers it with the test's script. A script
/// makes a request fail by throwing.
/// </summary>
internal sealed class ScriptedHttpMessageHandler : HttpMessageHandler
{
    private readonly object _gate = new();
    private readonly List<RecordedHttpRequest> _requests = [];
    private readonly Func<RecordedHttpRequest, CancellationToken, Task<HttpResponseMessage>> _respond;

    public ScriptedHttpMessageHandler(Func<RecordedHttpRequest, HttpResponseMessage> respond)
        : this((request, _) => Task.FromResult(respond(request)))
    {
    }

    /// <summary>Answers with a script that can wait, for example to hold a request open.</summary>
    public ScriptedHttpMessageHandler(Func<RecordedHttpRequest, CancellationToken, Task<HttpResponseMessage>> respond)
    {
        _respond = respond;
    }

    public IReadOnlyList<RecordedHttpRequest> Requests
    {
        get
        {
            lock (_gate)
            {
                return _requests.ToArray();
            }
        }
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        string body = request.Content is null
            ? string.Empty
            : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        RecordedHttpRequest recorded = new(
            request.Method,
            request.RequestUri!,
            request.Headers.Authorization?.ToString(),
            string.Join(", ", request.Headers.Accept),
            request.Headers.UserAgent.ToString(),
            request.Headers.TryGetValues("X-GitHub-Api-Version", out IEnumerable<string>? versions)
                ? string.Join(", ", versions)
                : null,
            request.Headers.IfNoneMatch.Count == 0 ? null : request.Headers.IfNoneMatch.ToString(),
            request.Headers.IfModifiedSince,
            request.Content?.Headers.ContentType?.MediaType,
            body);
        lock (_gate)
        {
            _requests.Add(recorded);
        }

        cancellationToken.ThrowIfCancellationRequested();
        HttpResponseMessage response = await _respond(recorded, cancellationToken).ConfigureAwait(false);

        // A real handler links the response to its request.
        response.RequestMessage ??= request;
        return response;
    }
}
