using JitHub.Git.Processes;
using JitHub.Git.Processes.Internal;
using JitHub.Git.Safety;
using JitHub.Git.Tests.TestSupport;
using Xunit;

namespace JitHub.Git.Tests.Safety;

public sealed class RepositoryCommandInspectorTests
{
    private static readonly GitWorktree Worktree = new(@"C:\repo", isOwnershipApproved: false);

    [Fact]
    public async Task InspectAsync_ListsSettingsWithoutRunningRepositoryPrograms()
    {
        FakeGitProcessRunner runner = new(_ => FakeGitProcessRunner.Exited(
            0,
            GitOutputBuilder.Config(("local", "core.sshcommand", "ssh -i key"), ("local", "user.name", "Someone"))));

        RepositoryCommandReport report = await new RepositoryCommandInspector(TestEngines.WithRunner(runner)).InspectAsync(Worktree, CancellationToken.None);

        RepositoryCommandSetting setting = Assert.Single(report.Settings);
        Assert.Equal("core.sshcommand", setting.Name);
        Assert.Equal(BackgroundGitWork.Fetch, setting.Pauses);
        GitProcessStartInfo start = Assert.Single(runner.Started);
        Assert.Equal("/dev/null", start.Environment["GIT_CONFIG_VALUE_1"]);
        Assert.Equal(GitStopBehavior.StopProcessTree, start.StopBehavior);
    }

    [Fact]
    public async Task InspectAsync_ReportsOutputItCantRead()
    {
        FakeGitProcessRunner runner = new(_ => FakeGitProcessRunner.Exited(0, "local\0unterminated"));

        GitCommandException exception = await Assert.ThrowsAsync<GitCommandException>(
            () => new RepositoryCommandInspector(TestEngines.WithRunner(runner)).InspectAsync(Worktree, CancellationToken.None));

        Assert.Equal(GitCommandFailure.UnexpectedOutput, exception.Failure);
    }
}
