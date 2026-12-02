using System;
using System.Net.Http;

namespace JitHub.Core.Tests.TestSupport;

/// <summary>One request sent to <see cref="ScriptedHttpMessageHandler"/>.</summary>
internal sealed record RecordedHttpRequest(
    HttpMethod Method,
    Uri Uri,
    string? Authorization,
    string Accept,
    string UserAgent,
    string? ApiVersion,
    string? IfNoneMatch,
    DateTimeOffset? IfModifiedSince,
    string? ContentType,
    string Body);
