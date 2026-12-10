using JitHub.Git.Processes.Internal;
using Xunit;

namespace JitHub.Git.Tests.Processes.Internal;

public sealed class GitProcessStartInfoTests
{
    [Fact]
    public void Validate_RequiresFilesForWorkThatFinishes()
    {
        GitProcessStartInfo start = Create(GitOutputMode.Pipes, GitStopBehavior.LetFinish, outputDirectory: null, timeout: null);

        Assert.Throws<InvalidOperationException>(start.Validate);
    }

    [Fact]
    public void Validate_RequiresAFolderForFiles()
    {
        GitProcessStartInfo start = Create(GitOutputMode.Files, GitStopBehavior.StopProcessTree, outputDirectory: null, timeout: null);

        Assert.Throws<InvalidOperationException>(start.Validate);
    }

    [Fact]
    public void Validate_RefusesATimeLimitForWorkThatFinishes()
    {
        GitProcessStartInfo start = Create(GitOutputMode.Files, GitStopBehavior.LetFinish, @"C:\out", TimeSpan.FromSeconds(1));

        Assert.Throws<InvalidOperationException>(start.Validate);
    }

    [Fact]
    public void Validate_AcceptsTheCombinationsTheExecutorUses()
    {
        Create(GitOutputMode.Pipes, GitStopBehavior.StopProcessTree, @"C:\out", TimeSpan.FromSeconds(1)).Validate();
        Create(GitOutputMode.Files, GitStopBehavior.StopProcessTree, @"C:\out", TimeSpan.FromSeconds(1)).Validate();
        Create(GitOutputMode.Files, GitStopBehavior.LetFinish, @"C:\out", timeout: null).Validate();
    }

    private static GitProcessStartInfo Create(GitOutputMode mode, GitStopBehavior stop, string? outputDirectory, TimeSpan? timeout) => new()
    {
        ExecutablePath = @"C:\Git\cmd\git.exe",
        Arguments = ["status"],
        WorkingDirectory = @"C:\repo",
        Environment = new Dictionary<string, string>(),
        OutputMode = mode,
        StopBehavior = stop,
        OutputDirectory = outputDirectory,
        Timeout = timeout,
    };
}
