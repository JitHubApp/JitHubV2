using System.ComponentModel;
using System.Text;
using JitHub.Git.Discovery;
using JitHub.Git.Redaction;

namespace JitHub.Git.Processes.Internal;

/// <summary>
/// Turns a command request into a running Git program with the right settings, and its
/// result into bytes or a <see cref="GitCommandException"/> whose message never contains
/// Git's output.
/// </summary>
internal sealed class GitCommandExecutor
{
    private const int ErrorOutputLimit = 4096;

    private readonly GitInstallation _installation;
    private readonly GitEngineOptions _options;
    private readonly IGitProcessRunner _runner;
    private readonly IGitHostEnvironment _host;

    public GitCommandExecutor(
        GitInstallation installation,
        GitEngineOptions options,
        IGitProcessRunner runner,
        IGitHostEnvironment host)
    {
        _installation = installation;
        _options = options;
        _runner = runner;
        _host = host;
    }

    /// <summary>Runs the command and returns its result, whatever its exit code.</summary>
    public async Task<GitProcessResult> RunAsync(GitCommandRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        GitProcessStartInfo startInfo = CreateStartInfo(request);

        GitProcessResult result;
        try
        {
            result = await _runner.RunAsync(startInfo, cancellationToken).ConfigureAwait(false);
        }
        catch (Win32Exception ex)
        {
            throw new GitCommandException(GitCommandFailure.StartFailed, exitCode: null, errorOutput: null, ex);
        }
        catch (IOException ex)
        {
            throw new GitCommandException(GitCommandFailure.StartFailed, exitCode: null, errorOutput: null, ex);
        }

        if (result.TimedOut)
        {
            throw new GitCommandException(GitCommandFailure.TimedOut, exitCode: null, ReadErrorOutput(result));
        }

        if (result.WasStopped && result.CancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }

        if (result.OutputTruncated)
        {
            throw new GitCommandException(GitCommandFailure.OutputTooLarge, exitCode: null, ReadErrorOutput(result));
        }

        return result;
    }

    /// <summary>Runs the command and returns its output, or throws when it exits with an error.</summary>
    public async Task<byte[]> RunForOutputAsync(GitCommandRequest request, CancellationToken cancellationToken)
    {
        GitProcessResult result = await RunAsync(request, cancellationToken).ConfigureAwait(false);
        if (result.ExitCode != 0)
        {
            throw new GitCommandException(GitCommandFailure.ExitCode, result.ExitCode, ReadErrorOutput(result));
        }

        return result.StandardOutput;
    }

    private GitProcessStartInfo CreateStartInfo(GitCommandRequest request)
    {
        bool isChange = request.Kind == GitWorkKind.Change;
        TimeSpan? timeout = request.Kind switch
        {
            GitWorkKind.Background => _options.BackgroundTimeout,
            GitWorkKind.Read => request.Timeout,
            _ => null,
        };

        return new GitProcessStartInfo
        {
            ExecutablePath = _installation.ExecutablePath,
            Arguments = ["--no-pager", .. request.Arguments],
            WorkingDirectory = request.WorkingDirectory,
            Environment = GitEnvironmentBuilder.Build(
                _host.GetVariables(),
                request.Kind,
                GitWorkSettings.For(request.Kind, request.ApprovedDirectory)),
            StandardInput = request.StandardInput,
            OutputMode = isChange || request.RunsHooks ? GitOutputMode.Files : GitOutputMode.Pipes,
            OutputDirectory = _options.OutputDirectory,
            StopBehavior = isChange ? GitStopBehavior.LetFinish : GitStopBehavior.StopProcessTree,
            Timeout = timeout,
        };
    }

    private static string ReadErrorOutput(GitProcessResult result)
    {
        string text = Encoding.UTF8.GetString(result.StandardError);
        if (text.Length > ErrorOutputLimit)
        {
            text = text[..ErrorOutputLimit];
        }

        return GitOutputRedactor.Redact(text);
    }
}
