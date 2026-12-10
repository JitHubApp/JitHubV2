using System.ComponentModel;
using System.Text;
using JitHub.Git.Processes;
using JitHub.Git.Processes.Internal;
using JitHub.Git.Tests.TestSupport;
using Xunit;

namespace JitHub.Git.Tests.Processes.Internal;

public sealed class GitCommandExecutorTests
{
    private const string Repository = @"C:\repo";

    [Fact]
    public async Task Background_IsStoppableWithTheEngineTimeLimitAndNoHooks()
    {
        GitProcessStartInfo start = await StartOf(new GitCommandRequest
        {
            Kind = GitWorkKind.Background,
            WorkingDirectory = Repository,
            Arguments = ["status"],
            Timeout = TimeSpan.FromMinutes(5),
        });

        Assert.Equal(TestEngines.FakeExecutable, start.ExecutablePath);
        Assert.Equal(["--no-pager", "status"], start.Arguments);
        Assert.Equal(Repository, start.WorkingDirectory);
        Assert.Equal(GitOutputMode.Pipes, start.OutputMode);
        Assert.Equal(GitStopBehavior.StopProcessTree, start.StopBehavior);
        Assert.Equal(TimeSpan.FromSeconds(10), start.Timeout);
        Assert.Equal("0", start.Environment["GIT_OPTIONAL_LOCKS"]);
        Assert.Equal("core.hooksPath", start.Environment["GIT_CONFIG_KEY_1"]);
        Assert.Equal("/dev/null", start.Environment["GIT_CONFIG_VALUE_1"]);
    }

    [Fact]
    public async Task Read_IsStoppableWithTheRequestsTimeLimit()
    {
        GitProcessStartInfo start = await StartOf(new GitCommandRequest
        {
            Kind = GitWorkKind.Read,
            WorkingDirectory = Repository,
            Arguments = ["log"],
            Timeout = TimeSpan.FromSeconds(42),
        });

        Assert.Equal(GitOutputMode.Pipes, start.OutputMode);
        Assert.Equal(GitStopBehavior.StopProcessTree, start.StopBehavior);
        Assert.Equal(TimeSpan.FromSeconds(42), start.Timeout);
        Assert.False(start.Environment.ContainsKey("GIT_OPTIONAL_LOCKS"));
    }

    [Fact]
    public async Task CommandsThatRunHooks_WriteToFiles()
    {
        GitProcessStartInfo start = await StartOf(new GitCommandRequest
        {
            Kind = GitWorkKind.Read,
            WorkingDirectory = Repository,
            Arguments = ["push"],
            RunsHooks = true,
        });

        Assert.Equal(GitOutputMode.Files, start.OutputMode);
        Assert.Equal(TestEngines.OutputDirectory, start.OutputDirectory);
        Assert.Equal(GitStopBehavior.StopProcessTree, start.StopBehavior);
    }

    [Fact]
    public async Task Change_IsAllowedToFinishAndWritesToFiles()
    {
        GitProcessStartInfo start = await StartOf(new GitCommandRequest
        {
            Kind = GitWorkKind.Change,
            WorkingDirectory = Repository,
            Arguments = ["commit"],
            StandardInput = Encoding.UTF8.GetBytes("message"),
        });

        Assert.Equal(GitOutputMode.Files, start.OutputMode);
        Assert.Equal(GitStopBehavior.LetFinish, start.StopBehavior);
        Assert.Null(start.Timeout);
        Assert.Equal("message", Encoding.UTF8.GetString(start.StandardInput.Span));
        start.Validate();
    }

    [Fact]
    public async Task ApprovedDirectory_IsTrustedForThisCommand()
    {
        GitProcessStartInfo start = await StartOf(new GitCommandRequest
        {
            Kind = GitWorkKind.Read,
            WorkingDirectory = @"D:\Shared\repo",
            ApprovedDirectory = @"D:\Shared\repo",
            Arguments = ["status"],
        });

        Assert.Equal("2", start.Environment["GIT_CONFIG_COUNT"]);
        Assert.Equal("safe.directory", start.Environment["GIT_CONFIG_KEY_1"]);
        Assert.Equal("D:/Shared/repo", start.Environment["GIT_CONFIG_VALUE_1"]);
    }

    [Fact]
    public async Task RunForOutputAsync_ReturnsOutputOnSuccess()
    {
        GitCommandExecutor executor = CreateExecutor(new FakeGitProcessRunner(_ => FakeGitProcessRunner.Exited(0, "hello")), out _);

        byte[] output = await executor.RunForOutputAsync(Request(), CancellationToken.None);

        Assert.Equal("hello", Encoding.UTF8.GetString(output));
    }

    [Fact]
    public async Task RunForOutputAsync_KeepsGitsErrorOutOfTheMessage()
    {
        const string error = "fatal: could not read from https://user:hunter2@example.com/repo.git";
        GitCommandExecutor executor = CreateExecutor(new FakeGitProcessRunner(_ => FakeGitProcessRunner.Exited(128, "", error)), out _);

        GitCommandException exception = await Assert.ThrowsAsync<GitCommandException>(
            () => executor.RunForOutputAsync(Request(), CancellationToken.None));

        Assert.Equal(GitCommandFailure.ExitCode, exception.Failure);
        Assert.Equal(128, exception.ExitCode);
        Assert.Equal("fatal: could not read from https://***@example.com/repo.git", exception.ErrorOutput);
        Assert.DoesNotContain("fatal", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("example.com", exception.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("hunter2", exception.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunForOutputAsync_KeepsOnlyTheStartOfLongErrorOutput()
    {
        string error = new('e', 10_000);
        GitCommandExecutor executor = CreateExecutor(new FakeGitProcessRunner(_ => FakeGitProcessRunner.Exited(1, "", error)), out _);

        GitCommandException exception = await Assert.ThrowsAsync<GitCommandException>(
            () => executor.RunForOutputAsync(Request(), CancellationToken.None));

        Assert.Equal(4096, exception.ErrorOutput.Length);
    }

    [Fact]
    public async Task RunAsync_ReportsATimeout()
    {
        GitCommandExecutor executor = CreateExecutor(
            new FakeGitProcessRunner(_ => Result(wasStopped: true, timedOut: true, cancellationRequested: false)),
            out _);

        GitCommandException exception = await Assert.ThrowsAsync<GitCommandException>(
            () => executor.RunAsync(Request(), CancellationToken.None));

        Assert.Equal(GitCommandFailure.TimedOut, exception.Failure);
        Assert.Null(exception.ExitCode);
    }

    [Fact]
    public async Task RunAsync_ReportsCancellationOfStoppedWork()
    {
        GitCommandExecutor executor = CreateExecutor(
            new FakeGitProcessRunner(_ => Result(wasStopped: true, timedOut: false, cancellationRequested: true)),
            out _);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => executor.RunAsync(Request(), CancellationToken.None));
    }

    [Fact]
    public async Task RunAsync_ReturnsChangesThatFinishedAfterCancellation()
    {
        GitCommandExecutor executor = CreateExecutor(
            new FakeGitProcessRunner(_ => Result(wasStopped: false, timedOut: false, cancellationRequested: true)),
            out _);

        GitProcessResult result = await executor.RunAsync(Request(GitWorkKind.Change), CancellationToken.None);

        Assert.Equal(0, result.ExitCode);
        Assert.True(result.CancellationRequested);
    }

    [Fact]
    public async Task RunAsync_ReportsOutputPastTheLimit()
    {
        GitCommandExecutor executor = CreateExecutor(
            new FakeGitProcessRunner(_ => new GitProcessResult(
                0,
                new CapturedOutput([1, 2, 3], Truncated: true),
                new CapturedOutput([], Truncated: false),
                wasStopped: true,
                timedOut: false,
                cancellationRequested: false)),
            out _);

        GitCommandException exception = await Assert.ThrowsAsync<GitCommandException>(
            () => executor.RunAsync(Request(), CancellationToken.None));

        Assert.Equal(GitCommandFailure.OutputTooLarge, exception.Failure);
    }

    [Theory]
    [MemberData(nameof(StartFailures))]
    public async Task RunAsync_ReportsAProgramThatDidntStart(Exception failure)
    {
        FakeGitProcessRunner runner = new(_ => FakeGitProcessRunner.Exited(0)) { StartFailure = failure };
        GitCommandExecutor executor = CreateExecutor(runner, out _);

        GitCommandException exception = await Assert.ThrowsAsync<GitCommandException>(
            () => executor.RunAsync(Request(), CancellationToken.None));

        Assert.Equal(GitCommandFailure.StartFailed, exception.Failure);
        Assert.Same(failure, exception.InnerException);
    }

    public static TheoryData<Exception> StartFailures => new()
    {
        new Win32Exception(2),
        new IOException("The pipe couldn't be created."),
    };

    private static GitProcessResult Result(bool wasStopped, bool timedOut, bool cancellationRequested) => new(
        0,
        new CapturedOutput([], Truncated: false),
        new CapturedOutput([], Truncated: false),
        wasStopped,
        timedOut,
        cancellationRequested);

    private static GitCommandRequest Request(GitWorkKind kind = GitWorkKind.Read) => new()
    {
        Kind = kind,
        WorkingDirectory = Repository,
        Arguments = ["status"],
    };

    private static async Task<GitProcessStartInfo> StartOf(GitCommandRequest request)
    {
        GitCommandExecutor executor = CreateExecutor(new FakeGitProcessRunner(_ => FakeGitProcessRunner.Exited(0)), out FakeGitProcessRunner runner);
        await executor.RunAsync(request, CancellationToken.None);
        return Assert.Single(runner.Started);
    }

    private static GitCommandExecutor CreateExecutor(FakeGitProcessRunner runner, out FakeGitProcessRunner used)
    {
        used = runner;
        return TestEngines.WithRunner(runner).Executor;
    }
}
