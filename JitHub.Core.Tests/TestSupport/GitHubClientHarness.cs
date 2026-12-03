using System.Net;
using System.Text;
using JitHub.Core.Services.GitHub;

namespace JitHub.Core.Tests.TestSupport;

/// <summary>
/// A <see cref="GitHubClientService"/> whose requests are recorded and answered
/// by the test's script, with a one-line description of each request.
/// </summary>
internal sealed class GitHubClientHarness : IDisposable
{
    private readonly HttpClient _httpClient;

    public GitHubClientHarness(Func<RecordedHttpRequest, HttpResponseMessage> respond)
    {
        Handler = new ScriptedHttpMessageHandler(respond);
        _httpClient = new HttpClient(Handler);
        Client = new GitHubClientService(_httpClient);
    }

    /// <summary>Answers every request with the same JSON.</summary>
    public GitHubClientHarness(string json, HttpStatusCode status = HttpStatusCode.OK)
        : this(_ => Json(json, status))
    {
    }

    public GitHubClientService Client { get; }

    public ScriptedHttpMessageHandler Handler { get; }

    /// <summary>Every request so far, one line each, joined with " | ".</summary>
    public string Requests => string.Join(" | ", Handler.Requests.Select(Describe));

    public static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    /// <summary>
    /// The method, path and query, sign-in header, API version, Accept header,
    /// and the content type and body when there is one.
    /// </summary>
    public static string Describe(RecordedHttpRequest request)
    {
        string line =
            $"{request.Method} {request.Uri.PathAndQuery} auth:{request.Authorization ?? "-"} " +
            $"version:{request.ApiVersion ?? "-"} accept:{request.Accept}";
        return request.ContentType is null ? line : $"{line} {request.ContentType} {request.Body}";
    }

    /// <summary>"completed", or the exception's type name and message.</summary>
    public static async Task<string> OutcomeAsync(Func<Task> call)
    {
        try
        {
            await call();
            return "completed";
        }
        catch (Exception exception)
        {
            return $"{exception.GetType().Name}: {exception.Message}";
        }
    }

    public void Dispose() => _httpClient.Dispose();
}
