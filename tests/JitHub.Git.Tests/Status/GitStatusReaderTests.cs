using JitHub.Git.Processes;
using JitHub.Git.Processes.Internal;
using JitHub.Git.Safety;
using JitHub.Git.Status;
using JitHub.Git.Tests.TestSupport;
using Xunit;

namespace JitHub.Git.Tests.Status;

public sealed class GitStatusReaderTests
{
    private static readonly GitWorktree Worktree = new(@"C:\repo", isOwnershipApproved: false);

    private static readonly byte[] StatusOutput = GitOutputBuilder.Records("# branch.oid (initial)", "# branch.head main", "? new.txt");

    [Fact]
    public async Task ReadAsync_ReadsEveryUntrackedFileAndSubmoduleChange()
    {
        FakeGitProcessRunner runner = new(_ => FakeGitProcessRunner.Exited(0, StatusOutput));

        GitStatusSnapshot snapshot = await new GitStatusReader(TestEngines.WithRunner(runner)).ReadAsync(Worktree, CancellationToken.None);

        Assert.Equal("new.txt", Assert.Single(snapshot.Entries).Path);
        GitProcessStartInfo start = Assert.Single(runner.Started);
        Assert.Equal(
            ["--no-pager", "status", "--porcelain=v2", "-z", "--branch", "--show-stash", "--untracked-files=all", "--ignore-submodules=none"],
            start.Arguments);
        Assert.False(start.Environment.ContainsKey("GIT_OPTIONAL_LOCKS"));
        Assert.Equal(Worktree.Path, start.WorkingDirectory);
    }

    [Fact]
    public async Task ReadInBackgroundAsync_ChecksSettingsThenReadsWithoutLocks()
    {
        FakeGitProcessRunner runner = new(start => FakeGitProcessRunner.Runs(start, "config")
            ? FakeGitProcessRunner.Exited(0, GitOutputBuilder.Config(
                ("system", "filter.crypt.clean", "git-crypt clean"),
                ("local", "filter.lfs.clean", "git-lfs clean -- %f"),
                ("local", "filter.lfs.process", "git-lfs filter-process")))
            : FakeGitProcessRunner.Exited(0, StatusOutput));

        GitBackgroundStatus status = await new GitStatusReader(TestEngines.WithRunner(runner)).ReadInBackgroundAsync(Worktree, CancellationToken.None);

        Assert.False(status.IsPaused);
        Assert.Equal("new.txt", Assert.Single(status.Snapshot!.Entries).Path);
        Assert.Empty(status.Commands.Settings);
        Assert.Collection(
            runner.Started,
            start => Assert.Equal(["--no-pager", "config", "--list", "-z", "--includes", "--show-scope", "--show-origin"], start.Arguments),
            start =>
            {
                Assert.Equal(
                    ["--no-pager", "status", "--porcelain=v2", "-z", "--branch", "--show-stash", "--untracked-files=normal", "--ignore-submodules=dirty"],
                    start.Arguments);
                Assert.Equal("0", start.Environment["GIT_OPTIONAL_LOCKS"]);
            });
    }

    [Fact]
    public async Task ReadInBackgroundAsync_PausesWhenTheRepositoryHasAFilter()
    {
        FakeGitProcessRunner runner = new(_ => FakeGitProcessRunner.Exited(
            0,
            GitOutputBuilder.Config(("local", "filter.crypt.clean", "git-crypt clean"))));

        GitBackgroundStatus status = await new GitStatusReader(TestEngines.WithRunner(runner)).ReadInBackgroundAsync(Worktree, CancellationToken.None);

        Assert.True(status.IsPaused);
        Assert.Null(status.Snapshot);
        Assert.Equal("filter.crypt.clean", Assert.Single(status.Commands.Settings).Name);
        Assert.True(FakeGitProcessRunner.Runs(Assert.Single(runner.Started), "config"));
    }

    [Fact]
    public async Task ReadInBackgroundAsync_StillReadsWhenOnlyFetchIsPaused()
    {
        FakeGitProcessRunner runner = new(start => FakeGitProcessRunner.Runs(start, "config")
            ? FakeGitProcessRunner.Exited(0, GitOutputBuilder.Config(("local", "credential.helper", "store")))
            : FakeGitProcessRunner.Exited(0, StatusOutput));

        GitBackgroundStatus status = await new GitStatusReader(TestEngines.WithRunner(runner)).ReadInBackgroundAsync(Worktree, CancellationToken.None);

        Assert.False(status.IsPaused);
        Assert.True(status.Commands.Blocks(BackgroundGitWork.Fetch));
    }

    [Fact]
    public async Task ReadAsync_ReportsOutputItCantRead()
    {
        FakeGitProcessRunner runner = new(_ => FakeGitProcessRunner.Exited(0, "? unterminated"));

        GitCommandException exception = await Assert.ThrowsAsync<GitCommandException>(
            () => new GitStatusReader(TestEngines.WithRunner(runner)).ReadAsync(Worktree, CancellationToken.None));

        Assert.Equal(GitCommandFailure.UnexpectedOutput, exception.Failure);
        Assert.IsType<FormatException>(exception.InnerException);
    }

    [Fact]
    public async Task ReadAsync_TrustsAnApprovedFolderForThisCommand()
    {
        FakeGitProcessRunner runner = new(_ => FakeGitProcessRunner.Exited(0, StatusOutput));

        await new GitStatusReader(TestEngines.WithRunner(runner)).ReadAsync(new GitWorktree(@"D:\Shared\repo", isOwnershipApproved: true), CancellationToken.None);

        Assert.Equal("D:/Shared/repo", Assert.Single(runner.Started).Environment["GIT_CONFIG_VALUE_1"]);
    }
}
