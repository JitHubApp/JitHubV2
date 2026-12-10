using System.Text;
using JitHub.Git.Processes.Internal;

namespace JitHub.Git.Tests.TestSupport;

/// <summary>Records each start request and answers with a scripted result.</summary>
internal sealed class FakeGitProcessRunner : IGitProcessRunner
{
    private readonly Func<GitProcessStartInfo, GitProcessResult> _respond;

    public FakeGitProcessRunner(Func<GitProcessStartInfo, GitProcessResult> respond)
    {
        _respond = respond;
    }

    public List<GitProcessStartInfo> Started { get; } = [];

    public Exception? StartFailure { get; set; }

    public static GitProcessResult Exited(int exitCode, string output = "", string error = "") =>
        Exited(exitCode, Encoding.UTF8.GetBytes(output), error);

    public static GitProcessResult Exited(int exitCode, byte[] output, string error = "") => new(
        exitCode,
        new CapturedOutput(output, Truncated: false),
        new CapturedOutput(Encoding.UTF8.GetBytes(error), Truncated: false),
        wasStopped: false,
        timedOut: false,
        cancellationRequested: false);

    /// <summary>Whether a started command's arguments, after <c>--no-pager</c>, begin with <paramref name="command"/>.</summary>
    public static bool Runs(GitProcessStartInfo startInfo, params string[] command) =>
        startInfo.Arguments.Skip(1).Take(command.Length).SequenceEqual(command);

    public Task<GitProcessResult> RunAsync(GitProcessStartInfo startInfo, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Started.Add(startInfo);
        if (StartFailure is not null)
        {
            throw StartFailure;
        }

        return Task.FromResult(_respond(startInfo));
    }
}
